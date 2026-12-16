import json
import os
import subprocess
from pathlib import Path

from langgraph.graph import END, START, StateGraph
from typing_extensions import TypedDict

from enterprise_support.audiences import draft_audiences
from enterprise_support.diagnosis import diagnose
from enterprise_support.intake import IntakeDraft, IntakeRequest, draft_intake
from enterprise_support.retrieval import retrieve

ROOT = Path(__file__).resolve().parents[1]


def load_evidence(unit: str, reference: str, actor: str) -> dict | None:
    port = os.environ.get("ENTERPRISE_WORKER_PORT", "8791")
    try:
        result = subprocess.run(
            ["node", "mcp/enterprise-read.ts", unit, reference, actor, port],
            cwd=ROOT, capture_output=True, text=True, encoding="utf-8", timeout=7, check=True,
        )
        evidence = json.loads(result.stdout)
        if isinstance(evidence, dict) and evidence.get("unit") == unit and evidence.get("reference") == reference:
            return evidence
    except (OSError, subprocess.SubprocessError, ValueError):
        pass
    return None


class Investigation(TypedDict, total=False):
    input: IntakeRequest
    draft: IntakeDraft
    evidence: dict | None
    unknowns: list[str]
    diagnosis: dict
    indexVersion: str
    guidance: list[dict]
    lexicalBaseline: list[dict]
    proposal: dict | None
    drafts: dict


def intake_node(state: Investigation):
    return {"draft": draft_intake(state["input"])}


def next_step(state: Investigation):
    return "conclude" if state["draft"].clarification else "collect"


def collect(state: Investigation):
    draft = state["draft"]
    actor = state["input"].actor
    evidence = load_evidence(draft.unit, draft.reference, actor) if actor else None
    return {"evidence": evidence, "unknowns": evidence.get("unknowns", []) if evidence else ["Scoped evidence unavailable"]}


def proposal_for(outcome: dict, evidence: dict | None) -> dict | None:
    if not evidence:
        return None
    action = outcome["action"]
    if action == "none":
        return None
    prerequisites = {
        "lookup_receipt": "Confirm the selected pending operation ID in the review workspace.",
        "manual_review": "Ask the assigned owner to provide the missing current schedule.",
        "refresh_review": "Compare the current evidence and send the affected reviews for approval.",
        "investigate": "Obtain the missing scoped record before choosing an action.",
    }
    return {
        "action": action, "reference": evidence["reference"], "stamp": evidence["stamp"],
        "operation": outcome.get("operation"), "prerequisite": prerequisites[action],
        "risk": "A release may be repeated or use superseded evidence if the current hold is bypassed.",
    }


def conclude(state: Investigation):
    draft = state["draft"]
    evidence = state.get("evidence")
    outcome = diagnose(draft.symptom, evidence)
    return {
        "evidence": evidence, "unknowns": state.get("unknowns", []),
        "diagnosis": outcome, "proposal": proposal_for(outcome, evidence),
        "drafts": draft_audiences(draft, outcome, evidence),
        **retrieve(draft.symptom if not draft.clarification else "", evidence),
    }


workflow = (
    StateGraph(Investigation)
    .add_node("intake", intake_node)
    .add_node("collect", collect)
    .add_node("conclude", conclude)
    .add_edge(START, "intake")
    .add_conditional_edges("intake", next_step, {"collect": "collect", "conclude": "conclude"})
    .add_edge("collect", "conclude")
    .add_edge("conclude", END)
    .compile()
)


def investigate(data: IntakeRequest) -> dict:
    result = workflow.invoke({"input": data}, {"recursion_limit": 6})
    return {key: value for key, value in result.items() if key != "input"}

import json
import os
import subprocess
from pathlib import Path

from enterprise_support.intake import IntakeRequest, draft_intake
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


def investigate(data: IntakeRequest) -> dict:
    draft = draft_intake(data)
    if draft.clarification or not draft.reference or not draft.unit:
        return {"draft": draft, "evidence": None, "unknowns": [], **retrieve("")}
    evidence = load_evidence(draft.unit, draft.reference, data.actor or f"{draft.unit}-partner")
    return {
        "draft": draft,
        "evidence": evidence,
        "unknowns": evidence.get("unknowns", []) if evidence else ["Scoped evidence unavailable"],
        **retrieve(draft.symptom, evidence),
    }

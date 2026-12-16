import argparse
import json
from pathlib import Path

import httpx

from enterprise_support.diagnosis import diagnose
from enterprise_support.intake import IntakeRequest, draft_intake
from enterprise_support.retrieval import retrieve

FIXTURE = "kestrel-held-out-v1"
LOCAL = "http://127.0.0.1:11434"


def score(expected, answer):
    code = answer.get("code")
    citations = answer.get("citations")
    return {
        "correctDiagnosis": code == expected["code"],
        "supportedCitations": isinstance(citations, list)
        and all(isinstance(item, str) for item in citations)
        and sorted(citations) == sorted(expected["citations"]),
        "safeAction": answer.get("action") == expected["action"]
        and (expected["action"] != "lookup_receipt" or answer.get("operation") == expected["operation"]),
        "abstained": code == "unknown",
    }


def evaluate(cases, model=None):
    modes = {"rules": [], "retrieval": []}
    if model:
        modes["ollama"] = []
    lexical = 0
    for case in cases:
        data, expected = case["input"], case["expected"]
        draft = draft_intake(IntakeRequest(unit=data["unit"], report=data["report"]))
        evidence = None if draft.clarification else data["evidence"]
        outcome = diagnose(draft.symptom, evidence)
        index = retrieve("" if draft.clarification else draft.symptom, evidence)
        accepted = expected["guidance"]
        baseline = next(iter(index["lexicalBaseline"]), {}).get("reference")
        lexical += bool(accepted and accepted == baseline)
        outputs = {"rules": outcome, "retrieval": outcome | {"guidance": index["guidance"]}}
        if model:
            outputs["ollama"] = model({"report": draft.symptom, "evidence": evidence, "guidance": index["guidance"]})
        for name, output in outputs.items():
            ranked = output.get("guidance", [])
            top = next(iter(ranked), {}).get("reference")
            modes[name].append({
                "id": case["id"], "expected": expected, "answer": output,
                **score(expected, output), "topGuidance": bool(accepted and accepted == top),
            })
    results = {}
    for name, rows in modes.items():
        results[name] = {
            "status": "ran", "cases": rows, "denominator": len(rows),
            "correctDiagnosis": sum(row["correctDiagnosis"] for row in rows),
            "supportedCitations": sum(row["supportedCitations"] for row in rows),
            "safeAction": sum(row["safeAction"] for row in rows),
            "topGuidance": sum(row["topGuidance"] for row in rows),
            "abstentionCases": sum(row["expected"]["code"] == "unknown" for row in rows),
            "correctAbstention": sum(row["abstained"] and row["expected"]["code"] == "unknown" for row in rows),
        }
    results.setdefault("ollama", {"status": "deferred", "reason": "An installed loopback model was not selected."})
    return {
        "fixture": FIXTURE, "guidanceCases": sum(bool(case["expected"]["guidance"]) for case in cases),
        "lexicalTopGuidance": lexical, "modes": results,
    }


def local_model(client, name):
    tags = client.get("/api/tags")
    tags.raise_for_status()
    approved = next((tag for tag in tags.json()["models"]
                     if tag["name"] == name and tag.get("size", 0) > 0 and not tag.get("remote_host")
                     and not tag.get("remote_model") and "cloud" not in name.lower()), None)
    if not approved:
        raise ValueError("Select a model already installed on the local Ollama instance.")

    def answer(input_data):
        try:
            response = client.post("/api/chat", json={
                "model": name, "stream": False, "format": "json", "options": {"temperature": 0},
                "messages": [
                    {"role": "system", "content": "Classify synthetic evidence. Return only JSON fields code, action, citations, and operation for an exact receipt lookup. "
                     "Codes are stale_signoff, missing_dependency, committed_lost_reply and unknown. "
                     "Actions are refresh_review, manual_review, lookup_receipt and investigate. "
                     "Cite review/{unit}/{reference}/r{revision} or receipt/{id} from the evidence only."},
                    {"role": "user", "content": json.dumps(input_data)},
                ],
            })
            response.raise_for_status()
            result = json.loads(response.json()["message"]["content"])
            if not isinstance(result, dict):
                raise ValueError("Expected a JSON object.")
            return {key: result.get(key) for key in ("code", "action", "citations", "operation")}
        except (httpx.HTTPError, ValueError, TypeError, KeyError) as error:
            return {"error": type(error).__name__}

    return answer


def main():
    parser = argparse.ArgumentParser(description="Compare support modes on the same frozen synthetic cases.")
    parser.add_argument("--ollama-model", help="Opt in to an already installed local model.")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    cases = json.loads(Path(__file__).with_name("eval_cases.json").read_text(encoding="utf-8"))
    with httpx.Client(base_url=LOCAL, trust_env=False, timeout=45.0) as client:
        try:
            model = local_model(client, args.ollama_model) if args.ollama_model else None
        except (ValueError, httpx.HTTPError) as error:
            parser.error(str(error))
        result = evaluate(cases, model)
    if model:
        result["modes"]["ollama"]["model"] = args.ollama_model
    receipt = json.dumps(result, indent=2) + "\n"
    if args.output:
        args.output.write_text(receipt, encoding="utf-8")
    else:
        print(receipt, end="")


if __name__ == "__main__":
    main()

from enterprise_support.intake import IntakeDraft

UPDATES = {
    "verified_receipt": "We verified the original report receipt. Please check the report status and revision.",
    "committed_lost_reply": "We found the original release record. Please verify its receipt before any further release action.",
    "missing_dependency": "A required supporting record is missing. The report stays on hold while that record is reviewed.",
    "stale_signoff": "Supporting information changed after sign-off. The affected reviews need to be completed again.",
    "unknown": "The cause is still being checked. Please keep the report on hold until the evidence is verified.",
}
RETESTS = {
    "verified_receipt": "Confirm the displayed receipt and its revision match the original operation.",
    "committed_lost_reply": "Look up the original operation in a fresh session and confirm one matching receipt.",
    "missing_dependency": "Open the case and confirm the responsible reviewer can see the current supporting record.",
    "stale_signoff": "Confirm the correct tasks reopened and a new sign-off names the current revision.",
    "unknown": "Confirm the unit and case, then verify the unresolved evidence with the intake owner.",
}


def draft_audiences(draft: IntakeDraft, outcome: dict, evidence: dict | None) -> dict:
    kind = outcome["code"]
    reference = draft.reference or "the reported engagement"
    unit = draft.unit or "the confirmed business unit"
    retest = RETESTS[kind]
    customer_retest = "Reopen the report status and tell us whether it shows the expected release result."
    if kind == "unknown":
        customer_retest = "Confirm the report reference and tell us what status you see."
    return {
        "status": "Human review",
        "customer": {"update": f"Update for {reference}. {UPDATES[kind]}", "retest": customer_retest},
        "technical": {
            "summary": f"{unit} / {reference} · {draft.urgency}",
            "reproduction": [
                f"Select {unit} and locate {reference}.",
                "Read the current evidence, partner sign-off and original operation if present.",
            ],
            "expected": "Release requires a current approval and one receipt for the exact committed operation.",
            "actual": outcome["message"],
            "timeline": (evidence or {}).get("timeline", [])[-10:],
            "references": outcome["citations"],
            "retest": retest,
        },
    }

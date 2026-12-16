import re

OPERATION = re.compile(r"\b[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\b", re.IGNORECASE)


def finding(code: str, message: str, action: str, citations: list[str] | None = None) -> dict:
    return {
        "code": code, "message": message, "action": action,
        "citations": citations or [], "uncertain": code == "unknown",
    }


def diagnose(report: str, evidence: dict | None) -> dict:
    if not evidence:
        return finding("unknown", "Confirm the unit and case, then obtain scoped evidence.", "investigate")
    if evidence.get("conflicts") or evidence.get("unknowns"):
        return finding("unknown", "Evidence conflicts or is incomplete. Keep the release held and verify the missing source.", "investigate")

    operations = {match.lower() for match in OPERATION.findall(report)}
    receipts = evidence.get("receipts", [])
    lost = set(evidence.get("lostReplies", []))
    eligible = [
        receipt for receipt in receipts if receipt["operation"] in lost
        and receipt["operation"] in operations
    ]
    if len(operations) > 1 or len(eligible) > 1:
        return finding("unknown", "Confirm one pending operation before using any receipt.", "investigate")
    if len(eligible) == 1:
        receipt = eligible[0]
        return finding("committed_lost_reply",
                       f"The recorded release committed before its reply was lost. Look up {receipt['operation']}.",
                       "lookup_receipt", ["receipt/" + receipt["id"]]) | {"operation": receipt["operation"]}
    if not operations and lost and not evidence.get("missingDependencies") and not evidence.get("staleSignOff"):
        return finding("unknown", "Confirm the exact operation before using a recorded receipt.", "investigate")
    verified = set(evidence.get("verifiedOperations", []))
    exact = [receipt for receipt in receipts if receipt["operation"] in operations and receipt["operation"] in verified]
    if len(exact) == 1:
        receipt = exact[0]
        return finding("verified_receipt", "The original receipt was verified. Confirm its revision in the customer report.",
                       "none", ["receipt/" + receipt["id"]]) | {"operation": receipt["operation"]}
    if operations and receipts and not any(receipt["operation"] in operations for receipt in receipts):
        return finding("unknown", "The receipt belongs to a different operation. Keep this operation held.", "investigate")

    reference = f"review/{evidence['unit']}/{evidence['reference']}/r{evidence['revision']}"
    if evidence.get("missingDependencies"):
        return finding("missing_dependency", "The current review is missing a required schedule. Request manual review.",
                       "manual_review", [reference])
    if evidence.get("staleSignOff"):
        return finding("stale_signoff", "The last sign-off belongs to an older revision. Compare and review the current evidence.",
                       "refresh_review", [reference])
    return finding("unknown", "The scoped evidence does not establish a cause. Keep the current hold.", "investigate")

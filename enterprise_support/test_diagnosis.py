import pytest
from fastapi.testclient import TestClient

from enterprise_support.app import app

client = TestClient(app, headers={"X-Lab-Support":"fixture-proxy"})
OPERATION = "00000000-0000-4000-8000-000000000042"
BASE = {
    "unit": "harbour", "reference": "KR-042", "revision": 2, "stamp": "fixture2", "source": "KS-042",
    "missingDependencies": [], "staleSignOff": False, "receipts": [], "unknowns": [], "lostReplies": [],
}


@pytest.mark.parametrize(("changes", "expected", "citation", "action"), [
    ({"missingDependencies": ["F"]}, "missing_dependency", "review/harbour/KR-042/r2", "manual_review"),
    ({"staleSignOff": True}, "stale_signoff", "review/harbour/KR-042/r2", "refresh_review"),
    ({"receipts": [{"id": "receipt-42", "operation": OPERATION, "revision": 2}], "lostReplies": [OPERATION]},
     "committed_lost_reply", "receipt/receipt-42", "lookup_receipt"),
    ({"conflicts": ["The release records disagree."]}, "unknown", None, "investigate"),
])
def test_grounded_branch_uses_actual_facts_or_abstains(monkeypatch, changes, expected, citation, action):
    monkeypatch.setattr("enterprise_support.investigation.load_evidence", lambda *args: BASE | changes)
    response = client.post("/investigate", json={"actor":"harbour-partner",
        "unit": "harbour", "report": f"Harbour KR-042 has a blocked release with operation {OPERATION}.",
    })
    assert response.status_code == 200
    diagnosis = response.json()["diagnosis"]
    assert diagnosis["code"] == expected
    assert diagnosis["action"] == action
    assert diagnosis["uncertain"] == (citation is None)
    if citation:
        assert citation in diagnosis["citations"]
    else:
        assert diagnosis["citations"] == []


def test_verified_operation_retires_the_lookup_recommendation(monkeypatch):
    monkeypatch.setattr("enterprise_support.investigation.load_evidence", lambda *args: BASE | {
        "receipts": [{"id": "receipt-42", "operation": OPERATION, "revision": 2}], "verifiedOperations": [OPERATION],
    })
    response = client.post("/investigate", json={"actor":"harbour-partner",
        "unit": "harbour", "report": f"Harbour KR-042 follow-up for {OPERATION}."})
    result = response.json()
    assert result["diagnosis"]["code"] == "verified_receipt"
    assert result["diagnosis"]["citations"] == ["receipt/receipt-42"]
    assert result["proposal"] is None


def test_same_revision_receipt_requires_the_reported_operation(monkeypatch):
    monkeypatch.setattr("enterprise_support.investigation.load_evidence", lambda *args: BASE | {
        "receipts": [{"id": "receipt-42", "operation": OPERATION, "revision": 2}], "lostReplies": [OPERATION],
    })
    response = client.post("/investigate", json={"actor":"harbour-partner","unit": "harbour", "report": "Harbour KR-042 has a new release with no reply."})
    assert response.json()["diagnosis"]["code"] == "unknown"


def test_an_older_receipt_cannot_diagnose_a_different_pending_operation(monkeypatch):
    older = "00000000-0000-4000-8000-000000000041"
    monkeypatch.setattr("enterprise_support.investigation.load_evidence", lambda *args: BASE | {
        "receipts": [{"id": "receipt-41", "operation": older, "revision": 1}], "lostReplies": [older],
    })
    response = client.post("/investigate", json={"actor":"harbour-partner",
        "unit": "harbour", "report": f"Harbour KR-042 lost reply for operation {OPERATION}.",
    })
    assert response.json()["diagnosis"]["code"] == "unknown"

from fastapi.testclient import TestClient

from enterprise_support.app import app


client = TestClient(app, headers={"X-Lab-Support":"fixture-proxy"})


def test_support_drafts_two_audiences_from_the_same_current_evidence(monkeypatch):
    evidence = {
        "unit": "harbour", "reference": "KR-042", "stamp": "case-r2", "revision": 2,
        "source": "KS-042", "staleSignOff": True, "missingDependencies": [], "receipts": [], "unknowns": [],
        "timeline": [{"action": "Reopened", "at": "2027-01-12T09:00:00Z", "actor": "harbour-preparer"}],
    }
    monkeypatch.setattr("enterprise_support.investigation.load_evidence", lambda *args: evidence)
    response = client.post("/investigate", json={"actor":"harbour-partner","unit": "harbour", "report": "Harbour KR-042 stale sign-off"})
    assert response.status_code == 200
    drafts = response.json()["drafts"]
    assert "KR-042" in drafts["customer"]["update"]
    assert "review/harbour/" not in drafts["customer"]["update"]
    assert drafts["customer"]["retest"]
    tech = drafts["technical"]
    assert tech["references"] == ["review/harbour/KR-042/r2"]
    assert tech["timeline"] == evidence["timeline"]
    assert tech["expected"] != tech["actual"]
    assert tech["reproduction"] and tech["retest"]
    assert drafts["status"] == "Human review"

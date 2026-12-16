from fastapi.testclient import TestClient

from enterprise_support.app import app


client = TestClient(app)


def test_intake_drafts_the_explicit_unit_case_and_urgency():
    response = client.post("/intake", json={
        "unit": "harbour", "report": "Urgent: Harbour KR-042 still has an unverified receipt.",
    })
    assert response.status_code == 200
    result = response.json()
    assert result["unit"] == "harbour"
    assert result["reference"] == "KR-042"
    assert result["urgency"] == "Urgent"
    assert result["symptom"] == "Urgent: Harbour KR-042 still has an unverified receipt."
    assert not result["clarification"]


def test_intake_asks_for_scope_when_report_is_ambiguous_or_foreign():
    for report in (
        "Harbour and Ridge KR-042 both show a hold.",
        "Ridge KR-042 has a lost reply.",
        "The receipt for KR-042 is missing.",
        "Harbour KR-042 or KR-043 shows a hold.",
    ):
        response = client.post("/intake", json={"unit": "harbour", "report": report})
        assert response.status_code == 200
        result = response.json()
        assert result["unit"] is None
        assert result["reference"] is None
        assert result["clarification"]

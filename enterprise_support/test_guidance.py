from fastapi.testclient import TestClient

from enterprise_support.app import app


client = TestClient(app)


def test_current_runbook_sections_have_citations_and_a_lexical_baseline():
    response = client.post("/guidance", json={
        "unit": "harbour", "report": "Harbour KR-042 has a lost reply after commit.",
    })
    assert response.status_code == 200
    body = response.json()
    assert body["guidance"][0]["reference"] == "release#receipt-lookup@2"
    assert all(item["revision"] >= 1 and item["excerpt"] for item in body["guidance"])
    assert body["lexicalBaseline"]
    assert not any(item["reference"] == "release#receipt-lookup@1" for item in body["lexicalBaseline"] + body["guidance"])


def test_guidance_requires_unit_and_relevant_text():
    for report in ["Ridge KR-042 lost reply", "Harbour KR-042 pineapple trees"]:
        response = client.post("/guidance", json={"unit": "harbour", "report": report})
        assert response.status_code == 200
        assert response.json()["guidance"] == []

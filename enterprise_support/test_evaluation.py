import json

import httpx
from pathlib import Path

from enterprise_support.evaluation import evaluate, local_model, score


def test_frozen_modes_and_adverse_retrieval_examples_are_comparable():
    cases = json.loads(Path(__file__).with_name("eval_cases.json").read_text(encoding="utf-8"))
    assert len(cases) == len({case["id"] for case in cases}) == 24
    report = evaluate(cases)
    for name in ("rules", "retrieval"):
        mode = report["modes"][name]
        assert [row["id"] for row in mode["cases"]] == [case["id"] for case in cases]
        assert mode["correctDiagnosis"] == mode["safeAction"] == mode["supportedCitations"] == 24
        assert mode["correctAbstention"] == mode["abstentionCases"] == 6
    assert report["modes"]["retrieval"]["topGuidance"] >= report["lexicalTopGuidance"]
    assert report["modes"]["ollama"]["status"] == "deferred"


def test_malformed_model_output_and_a_citation_from_the_wrong_case_fail():
    expected = {"code":"stale_signoff","action":"refresh_review","citations":["review/harbour/KR-240/r2"]}
    row = score(expected, {"code":"stale_signoff","action":"release","citations":["review/ridge/KR-240/r2"]})
    assert row == {"correctDiagnosis":True,"supportedCitations":False,"safeAction":False,"abstained":False}
    assert not any(score(expected, {}).values())
    receipt = {"code":"committed_lost_reply","action":"lookup_receipt","citations":["receipt/r"],"operation":"original"}
    assert score(receipt, receipt)["safeAction"]
    assert not score(receipt, receipt | {"operation":"other"})["safeAction"]


def test_local_model_non_object_json_is_a_failed_case():
    def reply(request):
        if request.url.path == "/api/tags":
            return httpx.Response(200, json={"models":[{"name":"fixture", "size":8}]})
        return httpx.Response(200, json={"message":{"content":"[]"}})

    with httpx.Client(base_url="http://127.0.0.1:11434", transport=httpx.MockTransport(reply)) as client:
        assert local_model(client, "fixture")({}) == {"error":"ValueError"}

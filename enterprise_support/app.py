import os
from hmac import compare_digest

from fastapi import FastAPI, Header, HTTPException

from enterprise_support.intake import IntakeDraft, IntakeRequest, draft_intake
from enterprise_support.investigation import investigate
from enterprise_support.retrieval import retrieve

app = FastAPI(title="Kestrel synthetic support")


@app.get("/health")
def health():
    return {"status": "ready", "mode": "offline"}


@app.post("/intake")
def intake(data: IntakeRequest) -> IntakeDraft:
    return draft_intake(data)


@app.post("/investigate")
def investigate_case(data: IntakeRequest, x_lab_support: str = Header(default="")) -> dict:
    expected = os.environ.get("PILOT_SUPPORT_TOKEN", "")
    if not expected or not compare_digest(x_lab_support.encode(), expected.encode()) or not data.actor:
        raise HTTPException(403, "Use the scoped application gateway.")
    return investigate(data)


@app.post("/guidance")
def guidance(data: IntakeRequest) -> dict:
    draft = draft_intake(data)
    return retrieve(draft.symptom if not draft.clarification else "")

from fastapi import FastAPI

from enterprise_support.intake import IntakeDraft, IntakeRequest, draft_intake
from enterprise_support.investigation import investigate

app = FastAPI(title="Kestrel synthetic support")


@app.get("/health")
def health():
    return {"status": "ready", "mode": "offline"}


@app.post("/intake")
def intake(data: IntakeRequest) -> IntakeDraft:
    return draft_intake(data)


@app.post("/investigate")
def investigate_case(data: IntakeRequest) -> dict:
    return investigate(data)

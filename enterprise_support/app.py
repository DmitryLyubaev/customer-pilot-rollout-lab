from fastapi import FastAPI

from enterprise_support.intake import IntakeDraft, IntakeRequest, draft_intake

app = FastAPI(title="Kestrel synthetic support")


@app.get("/health")
def health():
    return {"status": "ready", "mode": "offline"}


@app.post("/intake")
def intake(data: IntakeRequest) -> IntakeDraft:
    return draft_intake(data)

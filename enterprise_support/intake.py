import re
from typing import Literal

from pydantic import BaseModel, Field

Unit = Literal["harbour", "ridge", "plains"]
UNIT = re.compile(r"\b(harbour|ridge|plains)\b", re.IGNORECASE)
REFERENCE = re.compile(r"\b(?:KR|ALT)-\d{3}\b", re.IGNORECASE)
URGENCY = re.compile(r"\b(urgent|critical|production blocked)\b", re.IGNORECASE)


class IntakeRequest(BaseModel):
    unit: Unit
    report: str = Field(min_length=3, max_length=500)
    actor: str | None = Field(default=None, max_length=32)


class IntakeDraft(BaseModel):
    unit: Unit | None = None
    reference: str | None = None
    symptom: str
    urgency: Literal["Urgent", "Routine"]
    clarification: list[str] = Field(default_factory=list)


def draft_intake(data: IntakeRequest) -> IntakeDraft:
    report = " ".join(data.report.split())
    units = {match.lower() for match in UNIT.findall(report)}
    references = {match.upper() for match in REFERENCE.findall(report)}
    urgency = "Urgent" if URGENCY.search(report) else "Routine"
    questions = []
    if units != {data.unit}:
        questions.append("Confirm one business unit that matches your current scope.")
    if len(references) != 1:
        questions.append("Provide one engagement reference, for example KR-042.")
    if questions:
        return IntakeDraft(symptom=report, urgency=urgency, clarification=questions)
    return IntakeDraft(unit=data.unit, reference=next(iter(references)), symptom=report, urgency=urgency)

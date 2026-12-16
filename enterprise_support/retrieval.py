import json
import re
from functools import lru_cache
from pathlib import Path

INDEX_VERSION = "kestrel-runbooks-v1"
TOKEN = re.compile(r"[a-z][a-z-]{2,}")


@lru_cache(maxsize=1)
def indexed_sections():
    rows = json.loads(Path(__file__).with_name("runbooks.json").read_text(encoding="utf-8"))
    active = {}
    for row in rows:
        identity = (row["document"], row["section"])
        if identity not in active or row["revision"] > active[identity]["revision"]:
            active[identity] = row
    return tuple({**row, "reference": f"{row['document']}#{row['section']}@{row['revision']}"} for row in active.values())


def retrieve(text: str, evidence: dict | None = None) -> dict:
    tokens = set(TOKEN.findall(text.lower()))
    evidence = evidence or {}
    context = set()
    if evidence.get("receipts"):
        context.add("receipt")
    if evidence.get("staleSignOff"):
        context.add("stale")
    if evidence.get("missingDependencies"):
        context.add("dependency")

    def rank(use_context: bool):
        scored = []
        for section in indexed_sections():
            overlap = len(tokens.intersection(section["terms"]))
            if not overlap and not (use_context and section["topic"] in context):
                continue
            score = overlap + (4 if use_context and section["topic"] in context else 0)
            scored.append({
                key: section[key] for key in ("document", "section", "revision", "reference", "excerpt", "topic")
            } | {"score": score})
        return sorted(scored, key=lambda item: (-item["score"], item["reference"]))[:3]

    return {"indexVersion": INDEX_VERSION, "guidance": rank(True), "lexicalBaseline": rank(False)}

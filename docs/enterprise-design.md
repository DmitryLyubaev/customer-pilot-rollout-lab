# Kestrel enterprise pilot design

Kestrel Review Services is a fictional practice. Harbour owns the pilot cutover, Ridge is an expansion candidate, and Plains provides a legacy control. The partner wants a scoped decision, an explainable hold and a repeatable recovery.

## Architecture

| Option | Deployment and recovery | Review |
| --- | --- | --- |
| Shared workspace and separate unit records | One local Worker, API and database. Each unit has its own locked aggregate. Cutover, pending work and continuing release checks share one transaction boundary. | One screen can compare scoped outcomes and reuse the existing work queue. |
| Separate workspace per unit with an aggregation service | A separate database and service per unit provide a stronger infrastructure boundary. A read model needs to reconcile statuses and receipts across services. | Setup, cross-system recovery and five-minute navigation cost more for three synthetic units. |

Use the shared workspace. Existing Wattle and Banksia records have no enterprise state and retain their public contract. A tagged synthetic persona selects one unit. The server resolves scope and persists the policy, checkpoint, evidence and decision under that unit's lock. The Worker and support service read through scoped API contracts. Policy changes supersede review decisions only where the current evidence or route is affected. Source, mapping, policy and comparison revisions bind every cutover decision. A stop or fallback does not remove committed receipts.

```mermaid
flowchart LR
    CSV[Synthetic source] --> Web[Enterprise desk]
    Web --> API[ASP.NET Core]
    Web --> Worker[Local Hono Worker]
    Worker --> API
    API --> DB[(PostgreSQL unit record and receipts)]
    Support[Read-only support] --> MCP[Scoped MCP evidence]
    MCP --> Worker
    Worker --> Aspire[Aspire]
    API --> Aspire
    API --> Metrics[Prometheus and Grafana]
```

Use the existing Npgsql write path and an additive workspace representation. Use abortable fetch and a unit-keyed React view until caching provides a concrete benefit. Use lexical retrieval by default to keep the standard PostgreSQL image and the demo credential-free. The model route stays optional. Local model results and synthetic fixture results have separate receipts.

## Acceptance matrix

| Version | Acceptance |
| --- | --- |
| 73 | Discovery critical decisions appear as named hold reasons. |
| 74 | Harbour policy preview is read-only and its commit invalidates only affected reviews. |
| 75 | Correct mapped source imports twice without duplicating a case. Ambiguous rows appear in a preview. |
| 76 | Mapping, input and policy changes expire the prior readiness result. |
| 77 | Per-line comparison finds an equal-total swap and records no receipt. |
| 78 | A saved checkpoint resumes after restart. Fallback preserves committed work and reconciles pending changes. |
| 79 | A named supervisor binds a GO to the exact accepted Harbour candidate. |
| 80 | Free-text intake asks for clarification when unit or case is unclear. |
| 81 | Read-only MCP evidence is unit-scoped and reports unavailable sources. |
| 82 | Retrieval cites current versioned local guidance with a lexical baseline. |
| 83 | Diagnosis cites evidence and abstains where sources conflict. |
| 84 | Evidence changes expire a proposed action approval. |
| 85 | Customer and technical drafts contain distinct evidence and retest guidance. |
| 86 | Held-out labelled cases score diagnosis, citations, abstention and safety by mode. |
| 87 | Health is scoped, aggregated and can drill into the selected case. |
| 88 | Objectives handle the threshold, sustained breach, recovery and no data. |
| 89 | Classify slow partner, burst and missing telemetry without duplicate alerts. |
| 90 | Alerts have one owned incident and one escalation per deadline. |
| 91 | Timeline includes exact rollout markers and a control comparison. |
| 92 | Lab faults demonstrate bounded retries and exact receipt recovery. |
| 93 | Both incident audiences see a scoped evidence-linked report. |
| 94 | Legacy cohort, fixture seed, window and denominators are frozen. |
| 95 | Distinct actors and idempotent events yield adoption counts. |
| 96 | Stalls, resumed work, repeated exports and intentional holds stay distinct. |
| 97 | Guidance identifies a safe next action and dismisses without bypassing a hold. |
| 98 | Matched tasks expose steps, correctness, rework and measured browser time. |
| 99 | Fictional feedback has an explicit ranking and a matched retest. |
| 100 | Expansion report matches its download and requires fresh explicit approval. |

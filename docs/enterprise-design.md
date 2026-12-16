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

| Version | Acceptance | Implementation | Tests |
| --- | --- | --- | --- |
| v1.0.0.73 | Discovery critical decisions appear as named hold reasons. | [Source](../server/EnterpriseStore.cs) | [Check](../e2e/enterprise.spec.ts) |
| v1.0.0.74 | Harbour policy preview is read-only and its commit invalidates only affected reviews. | [Source](../server/EnterprisePolicy.cs) | [Check](../tests/PilotRollout.Tests/EnterpriseWorkspaceTests.cs) |
| v1.0.0.75 | Correct mapped source imports twice without duplicating a case. Ambiguous rows appear in a preview. | [Source](../server/EnterpriseMapping.cs) | [Check](../e2e/enterprise.spec.ts) |
| v1.0.0.76 | Mapping, input and policy changes expire the prior readiness result. | [Source](../server/EnterpriseReadiness.cs) | [Check](../e2e/enterprise.spec.ts) |
| v1.0.0.77 | Per-line comparison finds an equal-total swap and records no receipt. | [Source](../server/EnterpriseParallel.cs) | [Check](../e2e/enterprise.spec.ts) |
| v1.0.0.78 | A saved checkpoint resumes after restart. Fallback preserves committed work and reconciles pending changes. | [Source](../server/EnterpriseCutover.cs) | [Check](../e2e/enterprise.spec.ts) |
| v1.0.0.79 | A named supervisor binds a GO to the exact accepted Harbour candidate. | [Source](../server/EnterpriseAcceptance.cs) | [Check](../e2e/enterprise-gate.spec.ts) |
| v1.0.0.80 | Free-text intake asks for clarification when unit or case is unclear. | [Source](../enterprise_support/intake.py) | [Check](../enterprise_support/test_intake.py) |
| v1.0.0.81 | Read-only MCP evidence is unit-scoped and reports unavailable sources. | [Source](../mcp/enterprise-read.ts) | [Check](../e2e/enterprise-support.spec.ts) |
| v1.0.0.82 | Retrieval cites current versioned local guidance with a lexical baseline. | [Source](../enterprise_support/retrieval.py) | [Check](../enterprise_support/test_guidance.py) |
| v1.0.0.83 | Diagnosis cites evidence and abstains where sources conflict. | [Source](../enterprise_support/diagnosis.py) | [Check](../enterprise_support/test_diagnosis.py) |
| v1.0.0.84 | Evidence changes expire a proposed action approval. | [Source](../server/EnterpriseRemediation.cs) | [Check](../e2e/enterprise.spec.ts) |
| v1.0.0.85 | Customer and technical drafts contain distinct evidence and retest guidance. | [Source](../enterprise_support/audiences.py) | [Check](../e2e/enterprise-support.spec.ts) |
| v1.0.0.86 | Held-out labelled cases score diagnosis, citations, abstention and safety by mode. | [Source](../enterprise_support/evaluation.py) | [Check](../enterprise_support/test_evaluation.py) |
| v1.0.0.87 | Health is scoped, aggregated and can drill into the selected case. | [Source](../server/EnterpriseOperations.cs) | [Check](../e2e/enterprise-operations.spec.ts) |
| v1.0.0.88 | Objectives handle the threshold, sustained breach, recovery and no data. | [Source](../server/EnterpriseObjectives.cs) | [Check](../e2e/enterprise-ops-api.spec.ts) |
| v1.0.0.89 | Classify slow partner, burst and missing telemetry without duplicate alerts. | [Source](../server/EnterpriseSignals.cs) | [Check](../e2e/enterprise-ops-api.spec.ts) |
| v1.0.0.90 | Alerts have one owned incident and one escalation per deadline. | [Source](../server/EnterpriseIncidents.cs) | [Check](../tests/PilotRollout.Tests/EnterpriseWorkspaceTests.cs) |
| v1.0.0.91 | Timeline includes exact rollout markers and a control comparison. | [Source](../server/EnterpriseCorrelation.cs) | [Check](../e2e/enterprise-ops-api.spec.ts) |
| v1.0.0.92 | Lab faults demonstrate bounded retries and exact receipt recovery. | [Source](../server/EnterpriseExercises.cs) | [Check](../e2e/enterprise-exercise.spec.ts) |
| v1.0.0.93 | Both incident audiences see a scoped evidence-linked report. | [Source](../server/EnterpriseIncidentReport.cs) | [Check](../e2e/enterprise-metrics.spec.ts) |
| v1.0.0.94 | Legacy cohort, fixture seed, window and denominators are frozen. | [Source](../server/EnterpriseBaseline.cs) | [Check](../e2e/enterprise-adoption.spec.ts) |
| v1.0.0.95 | Distinct actors and idempotent events yield adoption counts. | [Source](../server/EnterpriseAdoption.cs) | [Check](../e2e/enterprise-adoption.spec.ts) |
| v1.0.0.96 | Stalls, resumed work, repeated exports and intentional holds stay distinct. | [Source](../server/EnterpriseFriction.cs) | [Check](../e2e/enterprise-adoption.spec.ts) |
| v1.0.0.97 | Guidance identifies a safe next action and dismisses without bypassing a hold. | [Source](../server/EnterpriseGuidance.cs) | [Check](../e2e/enterprise-adoption.spec.ts) |
| v1.0.0.98 | Matched tasks expose steps, correctness, rework and measured browser time. | [Source](../scripts/enterprise-study.ts) | [Check](../e2e/enterprise-study.spec.ts) |
| v1.0.0.99 | Fictional feedback has an explicit ranking and a matched retest. | [Source](../web/src/enterprise.tsx) | [Check](../e2e/enterprise-study.spec.ts) |
| v1.0.0.100 | Expansion report matches its download and requires fresh explicit approval. | [Source](../server/EnterpriseExpansion.cs) | [Check](../e2e/enterprise-expansion.spec.ts) |

# Rivergum dispatch | Local verification

Reviewed baseline `d2002fb` and product v1.0.0.16 on `feature/rivergum-dispatch-pilot`. This run used Windows, .NET SDK 10.0.201, Node.js 24.14.0, Chromium, PostgreSQL 17 and Aspire dashboard 17.0.0 through WSL Docker Compose. The partner, accounts, clock and jobs are synthetic.

## Evidence

| Check | Baseline | Rivergum build |
| --- | --- | --- |
| PostgreSQL xUnit | 12 passed | 21 passed |
| Playwright Chromium | 8 passed | 22 passed |
| .NET Release build | Passed | Passed with zero warnings and errors |

The original suite ran before implementation. The final suite retains the baseline tests. Locked restore and TypeScript checks passed. The [README](../README.md#automated-checks) lists the local regression commands. The [CI workflow](../.github/workflows/ci.yml) runs both suites on pushes and pull requests.

The original walkthrough sometimes read a queued response while the worker was still processing the visit. The updated test waits for that booking’s dispatch state, refreshes once and checks the visible row. A separate browser test detected two booking reads per click before the fix and one after it. Both tests passed five consecutive runs with retries disabled.

| Area | Observed result |
| --- | --- |
| Compatibility | From another working directory the API, root file, numeric release index and visible version agreed. Populated V6 preserved Juniper's paused pilot, UAT run ID and history through upgrade and two subsequent starts. |
| Demo launcher | `npm run demo` started an empty pilot. After `restart`, the API returned `1.0.0.16` and the original draft with both Brisbane routes. `quit` stopped the app. |
| Onboarding | Invalid rows left the old draft intact. A replacement draft invalidated readiness. Missing routes, contract differences, unavailable lookup and interrupted delivery fixtures blocked preflight. |
| Visit preview | Sydney was an hour late in December and agreed in July. A valid but incorrect route failed the field comparison. No create requests occurred during preflight or preview. |
| Approval | Changed evidence, wrong persona and the wrong depot blocked activation. Earlier confirmations stayed manual. The active mapping retains its approved draft ID across edits. |
| Delivery | The forced transaction failure rolled back both confirmation and outbox. Concurrent callbacks and duplicate partner requests produced one logical job. Changed requests were rejected. Juniper and Cedar produced zero intents. |
| Recovery | The partner committed before dropping the reply. A real process restart and lookup retained the job ID. A separate stop before the local save also recovered. An unavailable lookup stayed open. Confirmed absence allowed one retry, then review. |
| Support | At 299 synthetic seconds there were zero warnings. At 300 seconds there was one. Repeated checks kept one and recovery resolved it. A delayed POST prevented early lookup during a pause. |
| Conflict | A mismatched job stayed frozen. Old evidence and a blank reason failed. Two simultaneous decisions produced one effective resolution with the original ID. |
| Expansion | South stayed blocked at two of three. After correction it required its own approval. A separate South activation and pause kept queued work held across reactivation and restart. North continued. |
| Report | The expected cohort came from confirmations and activation intervals. A missing outbound row, unexpected job, duplicate including a wrong-depot copy, and failed partner read were detected. Downloaded cells matched the visible snapshot. |

## Presentation results

| Snapshot | North matches | Distinct jobs | Duplicates | Exceptions | South |
| --- | --- | --- | --- | --- | --- |
| [Before correction](evidence/before.csv) | 2 of 3 | 3 | 0 | 1 route conflict | Blocked, manual |
| [After correction](evidence/after.csv) | 3 of 3 | 3 | 0 | 0 | Eligible for UAT, manual |

The browser used three create requests and one lookup. Job 2 survived response loss. Job 3 kept its ID through route correction. The South visit stayed confirmed with no automated job. Both CSVs were downloaded during the [walkthrough](rivergum-walkthrough.md). To capture another pair, set `PILOT_EXPORT_DIR` to a disposable output directory and run `npx playwright test rivergum-demo.spec.ts` after the build with PostgreSQL running.

## Local traces

Aspire showed the callback receipt, processing, confirmation and send for RG-N-102 in one trace. The dispatcher POST carried that trace ID. After restart, the lookup linked back to the send span, its HTTP GET shared the lookup trace, and the recovered span had the lookup as parent. A separate xUnit exporter checks the relationships without Aspire. Trace IDs are specific to each presentation.

## Independent review and limits

The review identified an early lookup race, a duplicate hidden behind the wrong depot, offline readiness, the active draft label and retry identity. Regression checks cover these cases. The worker holds a PostgreSQL session lock during the HTTP call. The app reports Sending until the lock clears. The partner retains the original request separately from its corrected record.

The simulation uses one local application, separate HTTP transactions and a shared PostgreSQL service. Each new presentation gets a fresh schema. Aspire is shared across runs. Use the current trace ID. Roles are local markers, the CSV accepts three simple unquoted fields per row, and the support clock advances on demand. Live partner operations, production authentication, deployment and customer savings are outside this evidence.

## Proposed pull request

**Add Rivergum's depot onboarding, reliable dispatch and expansion decision**

Introduce four-part product versioning and a synthetic dispatch pilot alongside the existing rollout and recovery workflows. Save dispatch intent with each eligible booking confirmation, verify the partner's job before retrying and require reviewed evidence for route conflicts. Reconcile North independently of the queue before permitting South approval. Include the supervisor retest, support guide, local verification and both browser exports.

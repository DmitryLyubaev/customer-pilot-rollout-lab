# Customer Pilot Rollout Lab

## Enterprise pilot | Can we expand after a lost release reply?

Kestrel Review Services is a synthetic three-unit rehearsal. Reconcile a blocked migration, switch Harbour, recover a lost release reply by its original operation and decide whether Ridge should follow. Ridge can have complete imports and still lack the fee evidence required for expansion. Plains stays on legacy as the control.

Run `npm run enterprise-demo` with Node.js 24, .NET 10, Python 3.14 and local Docker Compose. Start with the [five-minute walkthrough](docs/enterprise-walkthrough.md) or use `npm run enterprise-demo -- --prepare` for the 90-second incident. [Discovery](docs/enterprise-discovery.md) · [Architecture and acceptance matrix](docs/enterprise-design.md) · [Cutover walkthrough](docs/enterprise-cutover.md) · [Gate 1 verification](docs/enterprise-v79-verification.md) · [HOLD screenshot](docs/evidence/enterprise/v79/cutover-hold.png) · [Support](docs/enterprise-support.md) · [Evaluation](docs/enterprise-evaluation.md) · [Gate 2 verification](docs/enterprise-v86-verification.md) · [Operations](docs/enterprise-operations.md) · [Gate 3 verification](docs/enterprise-v93-verification.md) · [Adoption and expansion](docs/enterprise-adoption.md) · [Scripted study](docs/enterprise-study.md) · [Gate 4 verification](docs/enterprise-v100-verification.md)

![Ridge expansion decision showing HOLD despite complete cohort imports](docs/evidence/enterprise/v100/ridge-hold.png)

```mermaid
flowchart LR
  UI[React desk] --> Worker[Local Hono Worker]
  Worker --> API[ASP.NET Core]
  API --> DB[(PostgreSQL)]
  API --> Support[Read-only FastAPI and LangGraph]
  Support --> MCP[Scoped MCP evidence]
  MCP --> Worker
  Worker --> Aspire[Aspire traces]
  API --> Aspire
  API --> Prometheus[Prometheus]
  Prometheus --> Grafana[Grafana]
```

## Engagement review | Can I release this report?

Wattle Ledger signed off WL-042 before a bank schedule changed. The two allocations move from A$120/A$80 to A$100/A$100 while the total remains A$200. Cash and bank reconciliation need a fresh review. Approval of unchanged fee schedule F1 still stands. The partner's old sign-off is superseded and release stays held.

Run `npm run review-demo` with Node.js 24, .NET 10 and Docker Compose v2. Begin with the [90-second incident](docs/engagement-walkthrough.md#90-second-incident) or run the [five-minute rehearsal](docs/engagement-walkthrough.md#five-minute-rehearsal) to reassign a review and look up the original release receipt after a lost reply and restart.

[Before](docs/evidence/engagement/before.png) · [Changed allocations](docs/evidence/engagement/comparison.png) · [Pilot brief](docs/engagement-brief.md) · [Support runbook](docs/engagement-support.md) · [Usability rehearsal](docs/engagement-usability.md) · [Verification](docs/engagement-verification.md)

## Finance pilot | Can I release these invoices?

Two customers would receive the wrong amounts even though both systems total A$200. The finance desk starts with a read-only preview, checks each work order and recovers an original invoice receipt after a lost response.

| Visit | Faulty preview | Approved amount | Recovered pilot |
| --- | ---: | ---: | --- |
| FIN-101 · A | A$80.00 | A$120.00 | Original A$120.00 receipt verified after restart |
| FIN-102 · B | A$120.00 | A$80.00 | A$80.00 invoice released after reconciliation |
| FIN-103 · Warranty | Excluded | A$0.00 | Excluded |
| **Decision** | **Hold despite A$200.00 total** | **A$200.00 total** | **Two original invoices, zero duplicates** |

Run `npm run billing` with Node.js 24, .NET 10 and Docker Compose v2. Laravel 13 runs in a separate PHP 8.4 container with its own SQLite volume. It starts only for the billing rehearsal. The portal owns approval and intent in PostgreSQL. The simulated billing partner owns its receipts.

[90-second and five-minute walkthrough](docs/billing-walkthrough.md) · [Customer brief](docs/billing-brief.md) · [Support runbook](docs/billing-support.md) · [Verification](docs/billing-verification.md) · [Before](docs/evidence/billing/before.png) · [After](docs/evidence/billing/after.png)

## Supervisor | Can I send another technician?

Rivergum South still shows Assigned. A technician might already be on the road. Use the [five-minute rehearsal](docs/south-walkthrough.md) to recover a missing departure, see a stale change refused and verify a lost receipt on the original job. All people, depots, devices and roles are fictional.

Run `npm run south` with Node.js 24, .NET 10 and Docker Compose v2. Open [South](http://127.0.0.1:5080/#south) and [Aspire](http://127.0.0.1:18888) in separate tabs. Choose **Prepare rehearsal** for the full story or **Open prepared incident** to start at the missing update. Type `restart` in the same terminal to keep the pilot. Type `quit` to stop.

[Acceptance brief](docs/south-brief.md) · [Blocked shift](docs/evidence/south/before.json) · [Reconciled shift](docs/evidence/south/after.json) · [Customer retest](docs/south-walkthrough.md#customer-retest-message)

## Engineering | How the decision is verified

The dispatcher owns field progress. The portal stores an ordered projection, approvals and durable intent in PostgreSQL. A fresh comparison identifies missing events. The dispatcher checks the reviewed revision again when it changes an assignment. Receipt lookup resolves a lost response without resending.

[Support runbook](docs/south-support.md) · [Verification and limits](docs/south-verification.md) · [Example case](docs/evidence/south/case.json) · [Linked Aspire spans](docs/evidence/south/aspire.json) · [Automated checks](#automated-checks)

Once South visits are linked, use a second terminal in the checkout to run `npm run support -- RG-S-203`. A local stdio client lists and calls two read-only tools. Only South visits 202 through 204 are accepted. `npm test` includes this real client check in the same Chromium suite used by CI.

## Original North dispatch demo

Rivergum Mobile Repairs needs to know whether a dispatcher already created a job before staff send another technician. This local simulation follows a depot file through supervisor approval, a lost HTTP response, conflict review and a decision about expanding to South.

Run `npm run demo` from this checkout with Node.js 24, .NET 10 and Docker Compose v2. It starts PostgreSQL and Aspire, installs the locked npm dependencies, builds the app and starts a fresh synthetic pilot. Open [Dispatch pilot](http://127.0.0.1:5080/#dispatch). Type `restart` in the running terminal to keep the same pilot or `quit` to stop the app. Starting the command again creates a new schema.

[Five-minute walkthrough](docs/rivergum-walkthrough.md) · [Support and retest guide](docs/rivergum-support.md) · [Verification report](docs/rivergum-verification.md) · [Before CSV](docs/evidence/before.csv) · [After CSV](docs/evidence/after.csv)

## Release index

The root `VERSION` tracks the product. npm package metadata, business revisions and UAT identifiers have separate lifecycles. [Rivergum brief and acceptance sequence](docs/rivergum-brief.md)

| Product | Delivered |
| --- | --- |
| v1.0.0.100 | Require current scoped evidence for an explicit expansion decision |
| v1.0.0.99 | Open mapping guidance at the reviewed panel and repeat the matched task |
| v1.0.0.98 | Measure matched browser paths for import, review and recovery |
| v1.0.0.97 | Offer scoped guidance with evidence-bound dismissals |
| v1.0.0.96 | Separate stalled reviews, intentional holds and reported detours |
| v1.0.0.95 | Count scoped workflow use from stable case events |
| v1.0.0.94 | Freeze the pre-rollout legacy cohort and reporting window |
| v1.0.0.93 | Export verified incident evidence and provision local metrics |
| v1.0.0.92 | Exercise unavailable, slow and lost replies with exact receipt recovery |
| v1.0.0.91 | Correlate incident markers with an aggregate control |
| v1.0.0.90 | Persist one owned incident and one escalation per deadline |
| v1.0.0.89 | Detect slow partner, demand burst and missing telemetry |
| v1.0.0.88 | Evaluate unit objectives with boundary, no-data and sustained checks |
| v1.0.0.87 | Show scoped health and drill into a matching support case |
| v1.0.0.86 | Score offline support against the same 24 labelled reports |
| v1.0.0.85 | Draft customer and technical updates for human review |
| v1.0.0.84 | Bind a human remediation decision to current scoped evidence |
| v1.0.0.83 | Ground diagnoses in scoped facts and abstain on conflicting evidence |
| v1.0.0.82 | Index current runbook guidance with explicit revisions and lexical baseline |
| v1.0.0.81 | Investigate through the existing MCP server with scoped read-only evidence |
| v1.0.0.80 | Draft scoped incident intake and ask when a case is ambiguous |
| v1.0.0.79 | Bind named supervisor GO to current UAT and downloadable decision |
| v1.0.0.78 | Resume unit cutover and reconcile fallback without replacing receipts |
| v1.0.0.77 | Reconcile frozen legacy and candidate rows in parallel |
| v1.0.0.76 | Bind readiness to exact source mapping and policy revisions |
| v1.0.0.75 | Map legacy rows and preserve scoped source identity |
| v1.0.0.74 | Version unit review policy and preview scoped changes |
| v1.0.0.73 | Record scoped enterprise discovery and critical decisions |
| v1.0.0.72 | Compare matched usability tasks and document the review rehearsal |
| v1.0.0.71 | Measure completed work rework and abandonment with a labelled fixture |
| v1.0.0.70 | Gate a second team through UAT and recover original release receipts |
| v1.0.0.69 | Escalate overdue reviews once and reassign the active decision |
| v1.0.0.68 | Expose read-only evidence and a simulated explanation |
| v1.0.0.67 | Show changed bank allocations and their unchanged total |
| v1.0.0.66 | Reopen dependent reviews and reject stale decisions |
| v1.0.0.65 | Bind reviews and partner sign-off to current evidence |
| v1.0.0.64 | Keep immutable schedules and explicit review dependencies |
| v1.0.0.63 | Resolve review personas and enforce team scope on the API |
| v1.0.0.62 | Open imported engagements from a filtered review queue |
| v1.0.0.61 | Dry-run and reconcile imported engagement work |
| v1.0.0.60 | Record supervisor go no-go and disable new billing without losing receipts |
| v1.0.0.59 | Measure missed discrepancies and benchmark indexed matching |
| v1.0.0.58 | Resume bounded comparison pages from a durable checkpoint |
| v1.0.0.57 | Generate the fixed-seed 10000-visit dataset and independent labels |
| v1.0.0.56 | Keep overlapping provider visits separate through receipts, exports and MCP |
| v1.0.0.55 | Map a second provider through a versioned source contract |
| v1.0.0.54 | Hand over invoice recovery to a fresh support operator |
| v1.0.0.53 | Pause new issues during receipt outages and recheck before resuming |
| v1.0.0.52 | Evaluate offline support drafts against a plain template |
| v1.0.0.51 | Expose scoped read-only billing evidence through MCP |
| v1.0.0.50 | Group aged receipt alerts and retain incident ownership |
| v1.0.0.49 | Trace .NET issue and Laravel receipt recovery across restart |
| v1.0.0.48 | Recover the original receipt after portal restart |
| v1.0.0.47 | Lose the response after the partner commits the invoice |
| v1.0.0.46 | Commit immutable billing intent and deduplicate partner issuance |
| v1.0.0.45 | Activate one reviewed South invoice within pilot scope |
| v1.0.0.44 | Bind supervisor approval to exact work-order evidence |
| v1.0.0.43 | Reject zero-dollar warranty invoices during UAT |
| v1.0.0.42 | Show a read-only finance comparison and hold decision |
| v1.0.0.41 | Match preview service lines by stable visit identity |
| v1.0.0.40 | Compare stable billable records despite equal totals |
| v1.0.0.39 | Reproduce the equal-total swap over Laravel HTTP |
| v1.0.0.38 | Require verified contiguous completion history |
| v1.0.0.37 | Import provider-scoped approved work orders |
| v1.0.0.36 | Require fresh evidence for continuation and support supervised rollback |
| v1.0.0.35 | Reconcile individual assignments and receipts at shift end |
| v1.0.0.34 | Export a scoped case bundle with offline integrity checks |
| v1.0.0.33 | Link field decisions and recovery traces across restart |
| v1.0.0.32 | Hold South changes after three failed checks |
| v1.0.0.31 | Recover a committed change by its original operation ID |
| v1.0.0.30 | Check assignment changes against the locked partner revision |
| v1.0.0.29 | Require current assignment evidence and exact approval |
| v1.0.0.28 | Expose two scoped read-only MCP support tools |
| v1.0.0.27 | Group evidence and claim one incident per job |
| v1.0.0.26 | Resume bounded history repair from a durable checkpoint |
| v1.0.0.25 | Detect silent loss at the ten-minute comparison |
| v1.0.0.24 | Quarantine unfamiliar codes and replay after reviewed correction |
| v1.0.0.23 | Buffer gaps until earlier revisions arrive |
| v1.0.0.22 | Commit status events and detect conflicting redelivery |
| v1.0.0.21 | Show the three South visits with separate booking and field states |
| v1.0.0.20 | Bind South activation to the accepted field contract |
| v1.0.0.19 | Compare partner codes with the supervisor log |
| v1.0.0.18 | Record ordered technician progress on the original dispatch job |
| v1.0.0.17 | Prepare an isolated South rehearsal through the North pilot |
| v1.0.0.16 | Export North reconciliation and hand the pilot back to the supervisor |
| v1.0.0.15 | Gate South on fresh North reconciliation and hold paused dispatches |
| v1.0.0.14 | Require fresh field evidence before resolving a conflicting job |
| v1.0.0.13 | Group dispatch alerts and correlate delivery and recovery traces |
| v1.0.0.12 | Recover lost replies by stable reference with one bounded retry |
| v1.0.0.11 | Deliver confirmed visits through a transactional outbox |
| v1.0.0.10 | Record depot-specific acceptance and gate activation |
| v1.0.0.9 | Compare proposed routes and wall times with customer examples |
| v1.0.0.8 | Check the dispatcher contract and depot routes |
| v1.0.0.7 | Validate and save Rivergum depot drafts |
| v1.0.0.6 | V6 compatibility at `d2002fb79bb459c26d2095d3f22ce04fbc6d352b` with an embedded release number |

## Original pilot

A fictional field-service team pilots a 2:00 pm local cutoff for same-day bookings. The lab shows how a failed acceptance case blocks rollout, how a passing revision is enabled for one account, and how the team verifies and rolls it back.

V2 follows Juniper after go-live. A simulated partner callback is accepted, but the booking stays Pending because the adapter has no mapping for `BOOKED`. The support engineer traces the failure, corrects the mapping, replays the stored event and verifies the recovery with the customer.

## Run locally

Install .NET 10 SDK, Node.js 24, and Docker with Compose v2. Run these commands from the checkout root.

```sh
docker compose up -d --wait
npm ci
npm run build
npm start
```

Open [the rollout screen](http://127.0.0.1:5080). PostgreSQL listens on loopback port 15449. The demo uses disposable synthetic data and local database credentials.

On Windows with Docker running inside WSL, use the following command in place of the first line. Keep that terminal open while you start the app or run the tests from another terminal.

```powershell
wsl.exe sh -c 'docker compose up -d --wait && docker compose logs --follow --tail 2 postgres aspire'
```

For a fresh incident with telemetry, stop the app and start it from PowerShell with a new schema:

```powershell
$env:PILOT_DB_SCHEMA = 'pilot_demo_' + [guid]::NewGuid().ToString('N')
$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://127.0.0.1:14318'
npm start
```

On Bash, use `export PILOT_DB_SCHEMA=pilot_demo_$(date +%s)` and `export OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:14318` before starting the app. Open the [local Aspire dashboard](http://127.0.0.1:18888) for traces and structured logs.

## Walkthrough

1. Run UAT for the seeded UTC candidate. At 2:00 pm Sydney time, the result is **Eligible** and the expected result is **Closed**. Activation is unavailable.
2. Edit the time basis to **Account local time**, keep **14:00**, and save the new revision. Run UAT again. The cases check 1:59 pm and 2:00 pm during Sydney summer and winter, plus a next-day booking.
3. Activate the passing revision for Juniper Field Services. In **Verify booking eligibility**, select **Sydney 14:00 (December)** and check the two accounts. Juniper is **Closed** and Cedar Service Desk is **Eligible**.
4. Stop and restart `npm start` and refresh the page. Check that Juniper's active revision and the activation record are still present.
5. Roll back Juniper. Verify it is **Eligible** again at 2:00 pm. History shows the activation and restoration, the revision IDs, and their timestamps.

See the [customer rollout guide](docs/customer-rollout-guide.md) for the plain-English acceptance brief, rollout verification and rollback steps.

## V2 incident walkthrough

1. On **Pilot rollout**, set the time basis to **Account local time**, keep **14:00** and save a new revision. Run acceptance and activate the passing revision for Juniper. Verify Cedar's active revision is still r1.
2. In **Booking status**, select Juniper, enter `JUN-104` and choose **Check booking status**. Keep this view open as the customer's original check.
3. In a second tab, open **Support timeline** and search the same reference. Choose **Send BOOKED callback** and note the accepted event ID. Refresh the timeline to see **Failed** with `UNMAPPED_STATUS`. The booking is Pending and has zero recorded confirmations.
4. Choose **Fix BOOKED mapping**, then **Replay original event**. Refresh until the replay shows **Applied**. Compare the original event ID and the two trace IDs. The support timeline shows one confirmation.
5. Back on the customer tab, choose **Check booking status** again. Confirm **Confirmed** for the same reference. Verify Cedar's `CED-204` is still Confirmed with active rollout revision r1.

The [recovery runbook](docs/booking-incident-runbook.md) includes the customer update, reconciliation checks and how to inspect both traces in Aspire.

## Missing callback recovery

Open **Callback recovery** and choose **Compare bookings**. The Juniper fixture `JUN-201` has a matching partner reference and a Confirmed snapshot, but the portal is Pending with no callback receipt. The comparison reads both records and the callback count in a read-only PostgreSQL transaction. [Implementation sequence](docs/recovery-implementation-sequence.md) · [V3 verification](docs/verification-v3.md)

Run recovery UAT and activate Juniper before approving work. On an eligible row, choose **Review recovery**, **Approve repair**, then **Apply approved repair**. The approval stores the exact comparison and the apply command rechecks it before queuing. The worker rechecks again under the booking lock. Use **Refresh approval** and look up the booking in **Support timeline** to see the recovery attempt. If the review is stale, run the comparison again. [V4 verification](docs/verification-v4.md)

To rehearse an interruption, compare the batch fixtures and choose **Review batch**, then **Approve batch and pause after first**. Refresh until the batch reports **Interrupted** and wait for the `JUN-301` checkpoint span in Aspire. Stop the ASP.NET Core app and start it again in the same terminal with the same PostgreSQL schema. Open **Callback recovery** and choose **Load last batch**. The new worker resumes the queued booking. The duplicate stays skipped and the conflicting partner reference remains visible for investigation. [V5 verification](docs/verification-v5.md)

Pause recovery from the pilot panel after verifying the result. The pause blocks new work for Juniper and leaves completed and queued attempts in PostgreSQL. The [end-to-end runbook](docs/recovery-pilot-runbook.md) covers the pilot gate, incident, recovery, customer retest and handover. [V6 verification](docs/verification-v6.md)

## Automated checks

The [enterprise verification report](docs/enterprise-v100-verification.md#reproduce-the-checks) includes the full offline suite and optional local telemetry checks.

With PostgreSQL running, stop the demo launcher and run the suites in sequence. On Linux, use `npx playwright install --with-deps chromium` to install browser dependencies with it.

```sh
npm ci
npx playwright install chromium
dotnet restore tests/PilotRollout.Tests/PilotRollout.Tests.csproj --locked-mode
dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj --configuration Release --no-restore
npm test
```

The two v1 Chromium tests cover failed and stale UAT, activation, account isolation, restart and rollback. The v2 Chromium test follows the same booking through the customer and support views and verifies replay again after a real server restart. The xUnit suite runs against PostgreSQL and checks receipt deduplication, mapping failure, concurrent replay, one confirmation and trace relationships. The GitHub Actions workflow runs both suites with PostgreSQL.

The recovery checks add read-only comparison, stale and late callback handling, batch restart, and the UAT and pause gate. Each browser test uses an isolated database schema.

ASP.NET Core evaluates the same booking rule for the eligibility API and UAT. PostgreSQL stores immutable revisions, the current candidate, acceptance results, active revisions and rollout events. Activation checks the current candidate and its latest passing run in the same transaction that changes the active revision and writes history. Rollback restores the previous revision from the activation record.

The callback API commits the event and a queued attempt before returning 202. The ASP.NET Core hosted worker claims attempts from PostgreSQL. It commits the outcome, booking update and unique confirmation together. The support API uses local demo personas, with an operator marker required on mapping and replay requests. Run the app, database and Aspire dashboard on loopback with synthetic data.

Use `docker compose down` to stop PostgreSQL and keep the demo state. Use `docker compose down --volumes` to discard the local demo data and start again with the seeded candidate. Prefix either command with `wsl.exe` when running Docker through WSL.

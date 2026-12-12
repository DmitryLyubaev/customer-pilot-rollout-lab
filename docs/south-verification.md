# South | Verification receipt

The baseline was `6da9d2062b4dab44180639d1982ebd375af2ef0c` on main. Each release has a matching VERSION and an entry in the descending README index. This report records local checks with synthetic data. [GitHub Actions](https://github.com/DmitryLyubaev/customer-pilot-rollout-lab/actions/workflows/ci.yml) records hosted results separately.

## Review fixes for 1.0.0.36

The application and tests at `e8184f9c972a85b74c98f8ba1fd33b6744323929` passed 51 PostgreSQL xUnit tests and 33 Playwright checks locally. The Playwright total includes 31 browser scenarios and two checks of the Aspire trace matcher. The Release build, TypeScript check and locked dependency restores passed.

- A failed check opened three cases after a clean comparison. The desk discarded the old report and its download, disabled **Continue South** and still allowed a protective hold. A fresh comparison showed three exceptions. The test also changes evidence through a separate request and refreshes the desk at the same simulated time.
- Five consecutive instrumented Chromium walkthroughs passed with retries disabled. For the 204 operation, the test now waits for the failed send and Applied partner decision on one trace. After restart it requires a distinct lookup trace linked to the original send span and a recovery child of that lookup.
- The final run again reconciled the three original jobs with one history repair, one refusal, one applied change and no duplicates or exceptions. The exported case passed verification and a modified timeline failed. The original example downloads and trace IDs below are retained for comparison.

The [CI workflow](../.github/workflows/ci.yml) runs the offline suites. The Aspire dashboard check runs separately on the local machine.

## Original regression checkpoints

| Product | Tested commit | PostgreSQL xUnit | Chromium Playwright |
| --- | --- | ---: | ---: |
| 1.0.0.16 | `6da9d20` | 21 | 22 |
| 1.0.0.21 | `8438de4` | 27 | 23 |
| 1.0.0.26 | `0f3593c` | 33 | 25 |
| 1.0.0.31 | `eb0dd61` | 39 | 27 |
| 1.0.0.36 | `5d43d2c` | 51 | 30 |

The original 1.0.0.36 run used Windows, Node.js 24.14.0, .NET SDK 10.0.201, Chromium 156.0.8078.4, PostgreSQL 17.12 and Aspire dashboard 17.0.0 through WSL Docker Compose. The [local commands](../README.md#automated-checks) use the same locked dependencies and suites as [CI](../.github/workflows/ci.yml). The browser suite includes the local MCP stdio client. No model or hosted credentials are required.

## Three visits at the same cut-off

[Before receipt lookup](evidence/south/before.json) and [after lookup](evidence/south/after.json) are downloads from the same browser rehearsal at **600 simulated seconds**. The simulated clock did not advance during the process restart. The job IDs in the two reports are identical. Other rehearsals have different event and operation IDs.

| Visit | Operator evidence | Decision |
| --- | --- | --- |
| RG-S-201 | Confirmed before activation | Manual, excluded from the three |
| RG-S-202 | No gap at 599 seconds. The 600-second comparison detected the missing last event | One history repair. Ari en route |
| RG-S-203 | Bea departed after approval. The partner refused the stale request | Keep Bea. No second technician |
| RG-S-204 | One partner commit. The portal still showed Cam pending lookup | Recover the receipt on the original operation. Dee assigned |

All three visits involved an operator in this deliberately faulted rehearsal. One lost update was detected by the due check and repaired on request. One stale reassignment was refused automatically. One lost reply required operator lookup. **Zero visits recovered unattended.** The blocked report had one unresolved exception. The clean report had three eligible visits, three distinct jobs, zero duplicates and zero exceptions. North remained at 3/3. The supervisor recorded continuation, then hold and rollback. These are synthetic observations, with no inference about customer adoption, money or time saved.

## Evidence sources

The original checks, launcher results, traces and downloads below are from `5d43d2c377e14cba9937da8362397cabd11ba885`. The review fixes above have a separate test result. No historical CSV or earlier verification report was replaced.

| Test | Observed result |
| --- | --- |
| Locked restore and Release build | npm clean install and locked .NET restore succeeded. TypeScript and Vite passed. Release build reported zero warnings and zero errors. |
| PostgreSQL | 51 passed, zero failed and zero skipped in 2 minutes 8 seconds. The database suite ran separately from the browser tests. |
| Browser and process boundary | The full Chromium suite passed in 2.5 minutes. The South walkthrough used a new disposable schema each time, stopped the server process, launched a new one with the same schema and recovered the operation by ID. |
| Repeatability | Five consecutive clean-schema walkthroughs passed with one Chromium worker and retries disabled in 1.3 minutes of wall time. |
| Launcher | `npm run south` started on Windows with WSL Docker. The incident shortcut ran through loopback HTTP. `npm run support -- RG-S-203` returned Bea en route and the refusal. After the Aspire checkpoint, terminal `restart` preserved job 6 and the pending operation. Receipt lookup, continuation, hold, rollback and `quit` succeeded. |
| Separate Aspire run | One instrumented Chromium rehearsal passed in 16.8 seconds of wall time including runner startup. Dashboard data and downloaded reports were checked together against the 204 operation. Only the selected identifiers, outcome, status and span relationships were retained. |
| Isolation | The browser compared Juniper and Cedar support records plus the rollout state before and after. RG-S-201 stayed confirmed, manual and unlinked. North remained eligible with 3/3 matches. The first shift decision referenced the downloaded clean report's ID. |
| Case integrity | The [204 bundle](evidence/south/case.json) passed the offline verifier. A separate test modified the downloaded timeline and received exit code 1. The same simulated second can contain different cases. The export uses each incident's own timeline boundaries. |

### Trace investigation

The [filtered Aspire evidence](evidence/south/aspire.json) records operation `e04c4a1e-b8c1-4b70-a02d-7c1a8a08f3cc` on job 6. The timeline, shift exports and the dashboard agree.

- The send and the Applied partner decision share trace `515be07f1920bda8b96b30de9e113609`. The sender recorded error status 2 because it received no confirmed receipt.
- On restart, lookup trace `265bfe5feea604cd138311a52221b28d` linked to send span `115815d6b7790754`. The recovery span's parent was lookup span `31b68b21fb20c4fb`. There was one send, one partner decision and one lookup for this operation.
- The trace export excludes HTTP metadata, raw messages, environment and resource attributes. Gap and notification parentage was checked separately through the in-memory OpenTelemetry collector in xUnit.

### Reproduce

Run the [ordinary checks](../README.md#automated-checks) first. Use one terminal at a time for the automated suites. The following commands assume the same freshly built app and running local Compose services.

```sh
npx playwright test south-demo.spec.ts --repeat-each=5 --workers=1 --retries=0 --reporter=list
node scripts/check-case.mjs docs/evidence/south/case.json
```

For a new instrumented run use a fresh PowerShell terminal. The test waits for the operation to reach Aspire before stopping the original process. Match the new case to its own operation ID in [Aspire](http://127.0.0.1:18888) using the [support runbook](south-support.md). The three browser downloads go to a new temporary folder. The filtered Aspire receipt is a separate observation.

```powershell
$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://127.0.0.1:14318'
$env:OTEL_BSP_SCHEDULE_DELAY = '100'
$env:SOUTH_VERIFY_ASPIRE = '1'
$env:SOUTH_EXPORT_DIR = Join-Path ([IO.Path]::GetTempPath()) ('south-' + [guid]::NewGuid().ToString('N'))
npx playwright test south-demo.spec.ts --workers=1 --retries=0 --reporter=list
node scripts/check-case.mjs (Join-Path $env:SOUTH_EXPORT_DIR 'case.json')
```

## What the checks cover

- The populated .16 schema retained the existing original request and clock through the upgrade and two more initializations. The prior rollout, booking, recovery and North tests remain in the suite.
- The swapped example fails before approval. Editing invalidates sign-off. A legal field movement advances one revision. Illegal movement adds nothing. Concurrent delivery, conflicting IDs, depot scope, delayed notifications, reviewed replay and page overlap are exercised against PostgreSQL.
- Two operators race to claim a case. Notes survive restart. The stdio client lists both tools, rejects unrelated references and unavailable writes, and leaves the observed state unchanged. There is no model in the loop.
- The service rejects altered, expired and stale proposals. A double send produces one operation. A lost receipt stays unresolved until verified, even when the assignment notification arrives first. Three failed probes suspend changes while notifications and lookup remain available. A healthy check requires supervisor action to resume.
- Equal totals with swapped technicians produce two exceptions. An incomplete read, missing receipt or changed evidence blocks continuation. A protective hold and withdrawal work offline and preserve history.
- Independent code review found interactions between quarantine, delayed notifications, receipt lookup and case exports. Focused regressions cover replay releasing its checkpoint, newer evidence surviving older receipts, conflicts against observed revisions, case separation at the same clock time, unknown partner evidence and omission of raw codes. Conflicting events arriving both before and after an authoritative check keep the case open. An independent reviewer rechecked the fix and compared the final downloads, checksum manifest and trace links. The real app traces South HTTP requests as well as the domain spans.

### Regression notes

An early browser assertion counted both table cells and the summary. It now checks the two affected cells directly. A database teardown deadlock was traced to a worker still polling when its schema was being dropped. The test fixture now awaits host shutdown before disposal.

During development some individual Windows runs had interrupted PostgreSQL connections. One North fixture lookup also failed while multiple rehearsals were running concurrently. These failures were observed before the final isolated run. No timeout was relaxed or assertion removed. Run the suites sequentially. If a setup fails, check Compose health and the North job book before starting a fresh isolated rehearsal.

## Scope and residual risk

This is one three-visit lab per disposable schema. A single locked portal document serializes field decisions. The loopback dispatcher commits in separate transactions. One reviewed operation per visit is supported. The cut-off compares two observations and cannot lock both systems. Fresh server checks and conditional partner writes remain necessary. A crash after saving intent but before a provable receipt needs investigation. No guarantee of distributed exactly-once delivery is made.

Local role headers simulate people. The clock advances through explicit checks. The dashboard is in memory. A production service would need real authentication, independent retention and capacity testing. Other browsers, production infrastructure and a live dispatcher were outside this run.

## Increment ledger

Each increment has a focused acceptance check. The phase totals above count the cumulative suites. The [database tests](../tests/PilotRollout.Tests/SouthTests.cs), [browser checks](../e2e/south.spec.ts), [complete journey](../e2e/south-demo.spec.ts) and [version check](../e2e/version.spec.ts) are versioned with the application.

| Version | Product commit | Acceptance scope |
| --- | --- | --- |
| 1.0.0.17 | `545d034b8d8843bcefd73a5f68184afe4c035a88` | Prepare an isolated South rehearsal through the North pilot |
| 1.0.0.18 | `6eb99b40be6debe0a35e09175d0e05d82c5b4ad6` | Record ordered technician progress on the original dispatch job |
| 1.0.0.19 | `fafa5f9bf2b4d3107768a0bbd09b5680c6f6e5e0` | Compare partner codes with the supervisor log |
| 1.0.0.20 | `23efdb46abe255c09801fe73a69d8771a58ef544` | Bind South activation to the accepted field contract |
| 1.0.0.21 | `8438de4b1ee0e9f4116508dcc93d7c13b32181b7` | Show the three South visits with separate booking and field states |
| 1.0.0.22 | `31e7d1d0544c6c9d75c6e30dd0cc6619d3674da7` | Commit status events and detect conflicting redelivery |
| 1.0.0.23 | `fa8585ba7f58e20b7b7baf2a0040f19523fb88f0` | Buffer gaps until earlier revisions arrive |
| 1.0.0.24 | `4710a9cca611ea56add5b35a6b75e54702aff435` | Quarantine unfamiliar codes and replay after reviewed correction |
| 1.0.0.25 | `df9aecc52f0c27d46785e361467df227fe6c94ad` | Detect silent loss at the ten-minute comparison |
| 1.0.0.26 | `0f3593cfd13c1e48355c3ebb1be12eaf07def2dc` | Resume bounded history repair from a durable checkpoint |
| 1.0.0.27 | `b0ad356438031a4001d0cd78302892a060b29b6d` | Group evidence and claim one incident per job |
| 1.0.0.28 | `b2cdcc6cae3d2d6315311120ab0b6ac6d531ebb1` | Expose two scoped read-only MCP support tools |
| 1.0.0.29 | `b664c8a5919bb937ea18c124244d52855042a1f2` | Require current assignment evidence and exact approval |
| 1.0.0.30 | `c02353537e128cb6037971895f251f39abc5f0a4` | Check assignment changes against the locked partner revision |
| 1.0.0.31 | `eb0dd6168d1cb094bd85a46b94d091544458a1cb` | Recover a committed change by its original operation ID |
| 1.0.0.32 | `f85236841fbcabafcf7dc11ded4b67be5bd4411b` | Hold South changes after three failed checks |
| 1.0.0.33 | `c8fb6dc1678bb5502a0bac4a80f86305fc3c74c2` | Link field decisions and recovery traces across restart |
| 1.0.0.34 | `91f8df97ac5af7f67a87c8bd952a19406a9ccc72` | Export a scoped case bundle with offline integrity checks |
| 1.0.0.35 | `f75c5fcaf0e0f7b19bf8c1258c4581cd2faa02ce` | Reconcile individual assignments and receipts at shift end |
| 1.0.0.36 | `5d43d2c377e14cba9937da8362397cabd11ba885` | Require fresh evidence for continuation and support supervised rollback |

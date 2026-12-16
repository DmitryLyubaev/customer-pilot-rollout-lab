# Engagement workspace verification

Product version v1.0.0.72. Final browser and demo commit `f4cafddbfd33bb0c12776e2c51b3c605d695db40`, built on v1.0.0.60 at `afaf463`. The branch is local. GitHub Actions is configured for the regression suite. This receipt records local results. Locked dependencies, Worker tests, xUnit and billing fixtures were also verified at release commit `b4bedccb572b19333f895cf395cadc558bcba621`. The follow-up changes are confined to the React team view and browser tests.

## Release checkpoints

| Stage | Commits in sequence | Verified outcome |
| --- | --- | --- |
| A, v61-v64 | `5eb7704`, `4a7162b`, `ed461fb`, `dd228af` | Windows Wrangler reached the original ASP.NET version endpoint and rejected malformed import with HTTP 400. Real PostgreSQL and Chromium matched three inputs to two imports and one hold. Retry made no new cases. Queue filters remained applied after opening a case and returning. Roles and evidence versions were checked at the server. |
| B, v65-v68 | `fb4591b`, `61e8f76`, `d2b243a`, `a035e21` | PostgreSQL rejected concurrent stale actions and sent missing dependencies to manual review. Chromium rejected the old tab and showed both changed allocations, two reopened reviews and unchanged fee approval. The control case stayed byte-for-byte equivalent. A local MCP client returned the sourced explanation. |
| C, v69-v72 | `cc5a3c6`, `ff91139`, `bf24c5f`, `b4bedcc` | PostgreSQL verified reminder deduplication, reassignment, durable receipts and the labelled measures fixture. Chromium verified second-team UAT and pause, the traced restart and lookup, and the matched handoff rehearsal. |

A reviewer submits `POST /review-gateway/teams/wattle/WL-042/approve` with the task ID, task version, decision reason and the schedule revision and digest shown in the current view. A current request records the reviewer and approval ID. The same request from the old B1 tab returns HTTP 409 `stale_review` after B2 replaces B1.

## Local regression and rehearsal

Tested on Windows with Node.js 24.14.0, .NET SDK 10.0.201, Chromium 156.0.8078.4, PostgreSQL 17.12, Docker Compose v5.4.0 via WSL, and Aspire 17.0.0.

| Check | Result |
| --- | --- |
| Locked npm and .NET setup, TypeScript, Vite and .NET Release build | Passed. The final .NET Release build reported zero warnings and errors. |
| Worker Vitest | 3 passed across 3 files. |
| xUnit with PostgreSQL | 69 passed, zero failed or skipped. 3m 12s. |
| Chromium Playwright, existing and new flows | 45 passed, zero failed or skipped. 5.2m. |
| Billing PHPUnit and Node fixture regressions | 3 PHPUnit tests with 15 assertions and 4 Node fixture tests passed. |
| Instrumented Chromium rehearsal, pilot control and matched usability | 3 passed in 40.0s. Includes the real Worker and API spans recovered from Aspire. |
| `npm run review-demo` | Passed. The clean command served v1.0.0.72 through the local Worker. Dry run, import and retry reconciled three rows. Terminal restart preserved both imported engagements and quit stopped the app. |

With Docker and the test runtimes ready, start `postgres`, `aspire` and `billing-simulator` through Compose. Use `wsl.exe docker compose` on this Windows machine. Windows used the system CA for Node and the lab database's loopback connection with pooling and SSL disabled. CI uses the Compose health checks and runs the standard Chromium suite.

```powershell
npm ci
dotnet restore tests/PilotRollout.Tests/PilotRollout.Tests.csproj --locked-mode
npx playwright install chromium
wsl.exe docker compose exec -T billing-simulator vendor/bin/phpunit --bootstrap vendor/autoload.php tests
node --test tests/billing-draft.test.mjs
npm run test:review-worker
dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj -c Release --no-restore
$env:BILLING_TEST='1'
$env:REVIEW_TEST='1'
npm test
$env:REVIEW_VERIFY_ASPIRE='1'
$env:OTEL_EXPORTER_OTLP_ENDPOINT='http://127.0.0.1:14318'
$env:OTEL_BSP_SCHEDULE_DELAY='250'
$env:REVIEW_EVIDENCE_DIR=Join-Path $env:TEMP 'engagement-review-v72'
npx playwright test e2e/review-demo.spec.ts e2e/review-usability.spec.ts --retries=0
```

## Evidence for the partner

[Migration reconciliation](evidence/engagement/migration.json) records the dry run, initial import and retry. [Signed baseline](evidence/engagement/before.json) and [reopened reviews](evidence/engagement/reopened.json) preserve the unchanged fee approval ID and unchanged WL-043. Two allocation lines move while A$200 holds. [Evidence explanation](evidence/engagement/explanation.json) includes the deterministic draft and rules-only summary. It references B1, B2 and F1.

In [Aspire](evidence/engagement/aspire.json), the Worker and API share the original release trace. The API reports an error after committing the release. A separate Worker and API lookup trace after restart links to the original API span. The operation ID matches [the sole durable receipt](evidence/engagement/released.json). The rehearsal also retries the same operation and receives the same receipt.

[Matched usability](evidence/engagement/usability.json) records five baseline and three guided actions with the same correct outcome and no unsafe attempts. The browser automation timing for the complete task was 512 ms for baseline and 555 ms for guided. No conclusions about human speed or customer adoption follow from this rehearsal.

## Interview handover

The partner asked whether work could be carried forward after a late schedule replacement. The equal total hid two changed allocations, and a spreadsheet approval could not identify reviewed evidence. The lab uses stable line IDs and stores decisions against immutable schedule revisions and digests in PostgreSQL. The Worker validates and composes requests. The ASP.NET service holds stale and incomplete decisions. An early local Worker request failed, and explicit manual redirect handling restored the real Windows Worker-to-API path. An early loss-of-response rehearsal also exposed a race before the UI showed the unknown outcome. The test now waits for the visible hold and Aspire checkpoint before restart. The final review also reproduced a stale response repainting the queue after a team switch. Keying the view by team isolated that response, and the new Chromium regression passed. The browser fixture allows a slower cold start of local Wrangler.

Codex implemented and exercised the synthetic flow and the recovery checks. Human usability testing is pending. All integration calls stayed on the local synthetic stack. The personas, UAT, metrics and explanation are simulated.

## Merge verification

The application fixes were tested at `4df7294`. A receipt for an earlier release leaves a newer unresolved operation on hold. Looking up the exact pending operation clears the hold. A draft explanation expires when an evidence revision or review decision changes.

- Locked setup and the Release build completed. All 69 xUnit tests, three Worker Vitest tests, three PHPUnit tests with 15 assertions, and four billing Node tests passed.
- Chromium ran all 47 scenarios. Forty-six passed on the full run. The existing stale-tab scenario timed out before its assertions during Wrangler startup on Windows. The local test harness now allows a gateway probe to complete and waits longer for cold startup on Windows.
- At `7d59274`, the stale-tab scenario passed on its own and all eight engagement scenarios passed together with Aspire enabled. The walkthrough preserved the F1 approval and the WL-043 control, then recovered the only revision 2 receipt from the original operation after restart. The matched scripted handoff remained five baseline actions and three guided actions.

[Merge rehearsal evidence](evidence/engagement/merge-rehearsal.json)

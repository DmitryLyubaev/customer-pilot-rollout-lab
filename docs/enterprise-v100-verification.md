# Gate 4 verification

Product v1.0.0.100. The tested release commit is `26e4393e1e2b3e706b6778543c151954ca0cc916`. The branch preserves the v72 public baseline and contains 28 separately versioned increments. All verification here is local on Windows with Node.js 24, .NET 10, Python 3.14 and isolated WSL Docker Compose services. The samples, users and commercial workflow are fictional.

The launcher verified a fresh prepare, a second prepare that preserved the same readiness and comparison IDs, a lost reply after commit, recovery of one original receipt after restarting the app and Worker, and a clean reset. The result also showed Harbour GO and Ridge HOLD. [Launcher receipt](evidence/enterprise/v100/launcher.json)

Independent review reproduced stale approvals after first evidence upload, premature approval of a candidate that had yet to be reimported, and stale approval returning after a later incident closed. The corrected checks bind the exact trial, imported candidate and current case and incident evidence. The browser test proves Ridge can show complete import coverage and equal compared totals while its critical row blocks expansion. After correction, the report shows eligibility with Ridge still on legacy. A separate PostgreSQL check demonstrates explicit rollout and renewed approval after fallback.

The readable expansion screen and its download carry the same unit, evidence revision, window and underlying events. The acceptance check separately recomputes every displayed figure from the exported source records. [Ridge HOLD](evidence/enterprise/v100/ridge-hold.json) · [Corrected Ridge recommendation](evidence/enterprise/v100/ridge-eligible.json) · [Harbour decision](evidence/enterprise/v100/harbour-decision.json) · [Harbour reconciliation from the same post-recovery report](evidence/enterprise/v100/harbour-reconciliation.json) · [Ridge reconciliation](evidence/enterprise/v100/ridge-reconciliation.json)

All four local milestone gates passed. [Onboarding](enterprise-v79-verification.md) · [Support](enterprise-v86-verification.md) · [Operations](enterprise-v93-verification.md)

| Final local check | Observed |
| --- | --- |
| Locked .NET restore and Release builds | Passed, zero build warnings or errors |
| PostgreSQL xUnit | 74 passed, zero failed or skipped |
| Playwright Chromium | 72 passed, zero failed or skipped |
| Separate instrumented Chromium | 7 passed, zero failed or skipped |
| Python support and evaluation | 15 passed |
| Worker Vitest | 3 passed |
| Billing PHPUnit | 3 passed with 15 assertions |
| Node billing and study assertions | 5 passed |
| Documented launcher commands on a fresh synthetic schema | Prepare, repeated prepare, app and Worker restart, exact lookup, reset and quit passed |

The metrics check verified five known fixture values through both Prometheus and the provisioned Grafana data source. The Aspire receipt check matched the operation on one committed release, then verified the Worker and linked API lookup on a fresh trace after restart. The separate browser pass also exercised the earlier engagement demo. The expansion report and download were checked at a 390 px viewport and the full suite used desktop Chromium through Playwright 1.64.1. The Worker test emitted a connection-close notice during completion and exited successfully.

[Final Aspire trace](evidence/enterprise/v100/enterprise-recovery-aspire.json) · [Incident report](evidence/enterprise/v100/incident-report.json) · [Grafana dashboard](evidence/enterprise/v100/grafana.png) · [Metric queries](evidence/enterprise/v100/platform-checks.json) · [Observed local timing](evidence/enterprise/v100/local-timing.json)

Ollama was deferred because no installed loopback model was available. The default support evaluation used 24 labelled synthetic reports. The usability comparison used scripted browser paths and zero human participants. See the release pull request for hosted check results.

## Reproduce the checks

Stop the demo launcher so the disposable verification project can use the loopback ports. The Windows run used PowerShell with Docker in WSL.

```powershell
npm ci
npx playwright install chromium
py -3.14 -m venv .wrangler/enterprise-py
$pilotPython = (Resolve-Path ./.wrangler/enterprise-py/Scripts/python.exe).Path
& $pilotPython -m pip install -r enterprise_support/requirements.lock
& $pilotPython -m pytest -q enterprise_support
wsl.exe sh -lc 'BILLING_OTLP_ENDPOINT= docker compose -p pilot-enterprise-verify --profile billing --profile operations up -d --build --wait postgres aspire billing-simulator prometheus grafana'
wsl.exe docker compose -p pilot-enterprise-verify exec -T billing-simulator vendor/bin/phpunit --bootstrap vendor/autoload.php tests
node --test tests/billing-draft.test.mjs tests/enterprise-study.test.mjs
$env:WRANGLER_SEND_METRICS = 'false'
$env:CLOUDFLARE_CF_FETCH_ENABLED = 'false'
npm run test:review-worker
dotnet restore tests/PilotRollout.Tests/PilotRollout.Tests.csproj --locked-mode
npm run build
dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj -c Release --no-restore
$env:BILLING_TEST = '1'
$env:REVIEW_TEST = '1'
$env:ENTERPRISE_SUPPORT_TEST = '1'
$env:ENTERPRISE_METRICS_TEST = '1'
$env:ENTERPRISE_PYTHON = $pilotPython
npx playwright test --workers=2 --retries=0
$env:REVIEW_VERIFY_ASPIRE = '1'
$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://127.0.0.1:14318'
npx playwright test e2e/enterprise-exercise.spec.ts e2e/enterprise-expansion.spec.ts e2e/enterprise-gate.spec.ts e2e/review-demo.spec.ts --retries=0
wsl.exe docker compose -p pilot-enterprise-verify --profile billing --profile operations stop
```

For Docker on the host, run Compose directly. Use `python3 -m venv` and set `ENTERPRISE_PYTHON` to the virtual environment interpreter on Linux. Use `npm run enterprise-demo -- --prepare` for the guided rehearsal. [Five-minute walkthrough](enterprise-walkthrough.md)

## Interview examples

**Forward deployed engineering.** In this personal synthetic lab, I turned a practice's rollout questions into a scoped gate, reconciled two allocations that shared the same total, and used version-bound acceptance to keep a missing fee schedule from being hidden by complete imports.

**Senior product support.** In the same synthetic lab, I investigated a report with a lost reply, followed the original commit across the Worker and API, recovered one persisted receipt after restart and wrote the customer's exact retest from that evidence.

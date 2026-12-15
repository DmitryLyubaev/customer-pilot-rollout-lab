# Billing pilot verification

Baseline `e78e863d2bc7e01e2282bf083d69c74234ed91d3` is v1.0.0.36. The product at `94917bea193a26d42253232d465feb6dbe53d4ad` is v1.0.0.60. All 24 increments are recorded in the README index. The regression and walkthrough below were rerun at `aa14165c9d42860292b7cd16182cafe541ccbbf4`, which fixes the comparison download and keeps the same product version. The examples below are synthetic.

| Checkpoint | Product commit | Observed result |
| --- | --- | --- |
| A · v1.0.0.42 | `5931b41` | Laravel HTTP returned A$80 and A$120 in the positional fixture. The Chromium shadow path found both row discrepancies behind A$200 totals, cleared the corrected preview and checked an empty partner register. |
| B · v1.0.0.48 | `2f76d9a` | Exact approval and selected pilot scope blocked direct unapproved actions. Two simultaneous issue calls shared one operation. After restart a mismatched receipt kept the hold. The matching receipt had the original ID. Approval, reconciliation and release produced the second invoice. |
| C · v1.0.0.54 | `95674fe` | The support walkthrough tested one owned incident for two alerts, partner outage, blocked issues during pause, read-only MCP, receipt-only recovery in a fresh browser session and resumption after reconciliation. |
| D · v1.0.0.60 | `94917be` | The second mapping preserved provider scope through portal, partner, export and MCP. A payer change at the same total invalidated approval. The batch resumed from 250 after restart and finished with 50 discrepancies. A concurrent-page database test and uninterrupted run matched the final evidence. |

## Regression and rehearsal

| Suite | Result |
| --- | --- |
| Locked restore, TypeScript, Vite and .NET release build | Passed. Zero .NET warnings or errors. |
| xUnit with PostgreSQL | 60 passed, zero failed or skipped. 3m 3s. |
| Playwright in Chromium | 39 passed, zero failed or skipped. 4.9m. |
| PHPUnit on PHP 8.4 | 3 passed, 15 assertions. An additional unsigned HTTP issue returned 403 with an empty register. |
| Offline support draft evaluation | 4/4 labelled outcomes. Generic template 0/4 for case-specific facts. |
| Comparison downloads | The faulty, warranty and corrected downloads each matched the displayed report, its mode and its evidence fingerprint. Switching providers cleared the old download. |
| Instrumented billing walkthrough | 1/1 on the review build with retries disabled. 21.5s scenario time. |
| Launcher and benchmark | `npm run billing`, terminal `restart` and `quit` worked using the documented checkout. The second portal process recovered the original invoice with one recorded issue request. The batch resumed at 250 and finished at 10,000 with 50 holds. |

Tested on Windows x64 with an Intel Xeon E3-1240 v3 and eight logical processors. The local run used Node.js 24.14.0, .NET SDK 10.0.201, Chromium 156.0.8078.4, PostgreSQL 17.12, PHP 8.4.28 with Laravel 13.47.0, SQLite 3.40.1 and Aspire 17.0.0 through WSL Docker Compose.

The v36 baseline was 51 xUnit and 33 Playwright checks. The billing tests add nine xUnit cases for import, completion, comparison, mapping, the 10,000-visit oracle and the database checkpoint. Six Chromium cases exercise real HTTP, simulated receipt recovery, support, provider isolation, batch restart and the full demo. The local trace checkpoints use a separate instrumented run. [GitHub Actions](https://github.com/DmitryLyubaev/customer-pilot-rollout-lab/actions/workflows/ci.yml) records the hosted offline checks separately.

```powershell
wsl.exe docker compose up -d --build --wait postgres aspire billing-simulator
npm ci --prefer-offline --no-audit --no-fund
npx playwright install chromium
dotnet restore tests/PilotRollout.Tests/PilotRollout.Tests.csproj --locked-mode
wsl.exe docker compose exec -T billing-simulator vendor/bin/phpunit --bootstrap vendor/autoload.php tests
node --test tests/billing-draft.test.mjs
dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj -c Release --no-restore
$env:BILLING_TEST = '1'
npm test
```

Use Docker directly on hosts with a native CLI. On this Windows machine Node used the OS certificate store through `NODE_OPTIONS=--use-system-ca`. The PostgreSQL connection used `SSL Mode=Disable;Pooling=false` for the local WSL forwarding path. The database port remains loopback. Run the suites in sequence.

For a local trace verification, keep Aspire and Laravel running. Set `BILLING_VERIFY_ASPIRE=1`, `OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:14318` and `OTEL_BSP_SCHEDULE_DELAY=250` alongside `BILLING_TEST=1`. Run `npx playwright test e2e/billing-demo.spec.ts --retries=0`. Set `BILLING_EVIDENCE_DIR` to save the synthetic downloads and screenshots.

## Evidence for the same synthetic operation

- [Before comparison](evidence/billing/before.json) and [screenshot](evidence/billing/before.png) show A$200 on both sides and two holds. The fault fixture never creates an invoice.
- [Unresolved report](evidence/billing/receipt-unresolved.json) shows one partner invoice and an unresolved portal intent. The [Aspire excerpt](evidence/billing/aspire.json) links the failed .NET issue span and the Committed Laravel child. The post-restart lookup trace links to that exact span and contains the Laravel lookup and verified recovery.
- [Recovered report](evidence/billing/after.json) and [screenshot](evidence/billing/after.png) show the original receipt and the second correct receipt, A$200.00 total, one warranty exclusion and no discrepancy.
- [Disabled report](evidence/billing/disabled.json) records the customer retest and disable action. The register matches the recovered report byte-for-byte when serialised consistently.

## Fixed-seed comparison

The batch contains 10,000 visits across two providers, 20 warranty visits and 9,990 preview rows. The 50 independently labelled defects include amount swaps, missing lines, duplicate rows and disallowed zero-dollar invoice rows. An equal aggregate gives a totals-only check no row-level signal. The indexed check keys observations by provider and the external visit ID. The measured full-scan reference repeatedly walks the same preview and isolates the lookup bottleneck. The recovered batch remains on HOLD because the synthetic faults remain in the input.

| Check | Caught | Missed | False holds | Flagged | Elapsed | Visits/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Aggregate totals | 0 | 50 | 0 | 0 | 0.84 ms | 11,970,314 |
| Row comparison with repeated full scans | 50 | 0 | 0 | 50 | 684.41 ms | 14,611 |
| Row comparison indexed by provider and visit | 50 | 0 | 0 | 50 | 11.44 ms | 873,797 |

The [resumed batch report](evidence/billing/batch.json) records the 10,000 checked visits, 50 held rows and final fingerprint. This exercise used a fresh launcher scope independently of the Chromium walkthrough.

The [benchmark output](evidence/billing/benchmark.json) measures the same seeded fixture for each algorithm after one warm-up. It excludes dataset generation, SQLite, PostgreSQL and HTTP latency. Timings describe this local run. CI asserts accuracy and equivalence without timing thresholds.

## Interview handover

The supervisor reported an equal total and a wrong charge. Replaying the positional join exposed which A$40 amounts moved between payers. Rechecking by stable visit, payer, currency and amount held both rows. The pilot then used a reviewed work order to issue one invoice, recovered the original receipt after losing the reply, and reconciled the second invoice. Support can report the evidence state, look up the original operation, and stop new issues while keeping completed records.

The sandbox uses synthetic roles, fixed provider mapping fixtures, a local simulator and one payable obligation per visit. A pause blocks new intents. A previously committed or in-flight intent stays available for investigation and lookup. Dashboard traces are ephemeral. The stored evidence proves the rehearsal and the labelled comparison. Live billing, commercial performance and real model results are outside this verification.

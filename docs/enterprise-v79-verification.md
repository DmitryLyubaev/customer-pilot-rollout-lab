# Gate 1 verification

Product v1.0.0.79. Tested code `70aad38a43e105c4f85de8d33aae84259e88372c` on Windows, .NET 10.0.201 and Node.js 24.14.0 with PostgreSQL, billing and Aspire in an isolated WSL Compose project.

| Check | Observed |
| --- | --- |
| Locked .NET restore and Release build | Passed |
| PostgreSQL xUnit | 70 passed, zero failed or skipped |
| Full Chromium suite | 57 passed, zero failed or skipped |
| Worker Vitest | 3 passed |
| Billing fixtures | 3 PHPUnit tests with 15 assertions, and 4 Node tests passed |
| Separate instrumented browser run | 5 passed |

The release increments used the existing Playwright server fixture with HTTP assertions. The initial assertions failed for the missing behaviour. The separate review reproduced a frozen import bypass and premature Ridge eligibility. The corrected gate rejects imports while frozen or reconciling, stops release when the exact mapped source moves, and reopens changed bank reviews while preserving F1. The previously running gate was stopped during its database checks when those findings arrived. The table records the full rerun on the correction.

The Harbour browser changed HOLD to GO, downloaded a decision tied to current readiness and comparison, then resumed from the saved checkpoint after restart. Ridge and Plains stayed on legacy. A second test received new source work after cutover and retained the same release receipt through fallback. The existing v72 instrumented scenario also recovered its original receipt through a linked Aspire lookup.

Run the standard regression commands in the README using the same disposable Compose project. Set `BILLING_TEST=1` and `REVIEW_TEST=1` for the full Chromium run. For the instrumented pass, also set `REVIEW_VERIFY_ASPIRE=1`, use the local OTLP endpoint and run `npx playwright test e2e/review-demo.spec.ts e2e/enterprise-gate.spec.ts --retries=0`. The Worker Vitest runtime printed a connection-close notice and exited successfully with all checks passing.

[HOLD screenshot](evidence/enterprise/v79/cutover-hold.png) · [Pilot screenshot](evidence/enterprise/v79/cutover-pilot.png) · [Signed decision](evidence/enterprise/v79/cutover-go.json) · [v72 regression trace](evidence/enterprise/v79/review-regression-aspire.json) · [Customer retest](enterprise-cutover.md)

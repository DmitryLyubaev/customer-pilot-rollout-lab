# Gate 3 verification

Product v1.0.0.93. The operations changes were reviewed independently. The full local regression passed on `f53873503ef25d3a5be24fcdeb6eb7a282866e63`. The application and xUnit code were unchanged from `c998936`. The isolated Windows and WSL setup runs PostgreSQL, the billing simulator, Aspire, Prometheus and Grafana.

The initial instrumented run found the paused attempt before the committed span for the same operation. The corrected matcher selects a single committed span and links the fresh lookup to it. Review also reproduced an outage with no retry button, a replay that appeared verified while its receipt was pending, and an old sample accepted for closure. The corrected flow retries the stored unsent operation, holds all new releases or replays for the case until exact lookup and requires a fresh post-clear observation.

Focused Chromium checks passed the corrected failure exercise and the Prometheus/Grafana query. Both sources returned 10 for the Harbour backlog fixture. A response delay has its own pending verification, and a PostgreSQL check confirms that an unrelated lookup cannot clear it. The browser verifies one receipt per revision after recovering a lost second receipt. The report export names both the operation and receipt and exactly matches the server's displayed report data.

| Local check | Observed |
| --- | --- |
| Locked restore and Release builds | Passed |
| PostgreSQL xUnit | 72 passed, zero failed or skipped |
| Chromium | 66 passed, zero failed or skipped |
| Separate instrumented Chromium | 6 passed |
| Python support and evaluation | 15 passed |
| Worker Vitest | 3 passed |
| PHP and Node billing | 3 PHPUnit tests with 15 assertions and 4 Node tests passed |

The fixture checks independently queried five values through both services. The 350 ms injected delay and observed local browser time are recorded separately from the 15-minute simulated incident deadline. Vitest printed a connection-close notice and exited successfully.

Run the usual local regression with `REVIEW_TEST=1`, `BILLING_TEST=1`, `ENTERPRISE_SUPPORT_TEST=1` and `ENTERPRISE_METRICS_TEST=1`. Start Prometheus and Grafana using the Compose operations profile. Set `REVIEW_VERIFY_ASPIRE=1` and the local OTLP endpoint for the separate instrumented check. See the operations desk guide for the fixture sequence.

[Operations guide](enterprise-operations.md) · [Grafana dashboard](evidence/enterprise/v93/grafana.png) · [Metric checks](evidence/enterprise/v93/platform-checks.json) · [Local timing](evidence/enterprise/v93/local-timing.json) · [Linked recovery trace](evidence/enterprise/v93/enterprise-recovery-aspire.json) · [Incident report](evidence/enterprise/v93/incident-report.json)

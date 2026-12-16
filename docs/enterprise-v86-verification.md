# Gate 2 verification

Product v1.0.0.86. Final support corrections are in `c838daa10627badbf68e8668a305b42b92a65895`. The local setup uses Windows, Node.js 24, .NET 10, Python 3.14 and an isolated WSL Compose project for PostgreSQL, Aspire and the billing regression.

| Focused check | Observed |
| --- | --- |
| Python support and evaluation | 14 passed |
| Full app build | Passed, zero warnings or errors |
| Read-only support through Worker, FastAPI and MCP | Passed in Chromium on the final corrections |
| Stale support decision and decision reversal | Passed in Chromium on the preceding correction |
| Fixture evaluation | 24 reports per offline mode, including 6 expected abstentions |

The independent review found that same-revision receipts could resolve an unqualified report, and timeline-only changes left an old approval current. Expected-failure tests reproduced both. The corrections require the exact operation, include timeline changes in the evidence stamp and preserve decision reversals. A follow-up test reproduced a direct API action on contradictory evidence. The final guard rejected it. A malformed model response now counts as a failed case rather than stopping evaluation.

The initial full run passed 58 of 59 browser cases and exposed the timeline defect. The concurrent xUnit run passed 68 of 70 cases and hit two four-second HTTP timeouts in the existing South workflow. The full rerun is pending.

Ollama was unavailable locally. The optional model evaluation remains deferred. The default retrieval index uses local lexical and evidence signals.

[Support walkthrough](enterprise-support.md) · [Evaluation results](enterprise-evaluation.md) · [Browser evidence](evidence/enterprise/v86/support-audiences.png)

# Billing pilot implementation plan

The finance supervisor needs to explain two incorrect invoice amounts behind matching daily totals and decide whether the next release is safe. The approved lab uses the existing booking and technician history, a separate PostgreSQL billing area and a PHP 8.4 Laravel partner with SQLite. All identifiers and data are synthetic.

| Versions | Files and interfaces | Phase check |
| --- | --- | --- |
| 37-42 | BillingStore imports provider-scoped work orders. BillingCompletion reads linked jobs and validates contiguous history. BillingPartner speaks HTTP to billing-simulator. BillingComparison returns row reasons. BillingView shows the read-only result. | PostgreSQL, PHPUnit and Chromium prove A$200 on both sides, exactly two bad rows, input-order independence and zero invoices. |
| 43-48 | BillingPilot stores exact approved snapshots, pilot scope and durable intents. Laravel owns its business-key uniqueness and original receipts. Issue commits once. Lookup verifies the full order on restart. | Stale approvals, direct requests, both invoice releases and lost response across process restart. |
| 49-54 | Billing tracing links the original send to lookup, including the HTTP server span. BillingSupport groups incidents, exposes scoped evidence and powers the operator persona and offline response evaluation. | Aspire, MCP tool boundary, outage pause, handover and retest. |
| 55-60 | Versioned provider mappings feed the same engine. BillingBatch stages a fixed snapshot and page checkpoints in PostgreSQL. A separate oracle labels 10,000 visits. Supervisor sees a scoped go/no-go. | Overlapping IDs, resume equivalence, benchmark and independent report counts. |

Keep product VERSION and the release index current. Prefer one verified product commit per observable increment. Run focused tests first at each boundary, then the existing xUnit and Chromium suites plus the new PHP, HTTP and browser checks. Record machine, dataset, checks and deferred work in the verification receipt. Run the one-command demo against an isolated schema and simulator scope.

Probe fresh versus stale approvals with equal totals, ambiguous and concurrent writes, aged or absent receipts, overlapping identifiers in exports and slow/down partners. Preserve original evidence and apply status changes through supported interfaces. Run the benchmark outside CI timing assertions.

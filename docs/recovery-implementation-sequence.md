# Callback recovery implementation sequence

Baseline: v2 on main at `cb62445`. Reuse the ASP.NET Core hosted worker, PostgreSQL booking lock and confirmation ledger, React lab views and local Aspire dashboard. Each release carries its own verification receipt.

| Release | Implementation and acceptance |
| --- | --- |
| V3 | Load a disposable partner snapshot and compare it with Juniper's booking and callback receipt records in a read-only transaction. Show the missing callback and prove that both accounts and rollout state stay unchanged. |
| V4 | Bind an operator approval to the exact comparison. Recheck it when queuing and when processing the repair. Use the callback worker and its confirmation ledger. Exercise stale approval, competing callback and replay. |
| V5 | Persist a batch and separate queued items from duplicates and conflicts. Commit the first repair and checkpoint, then stop and restart the app. Resume queued work and inspect outcomes in the support timeline and Aspire. |
| V6 | Gate new recoveries on an account-specific UAT pass and activation. Verify that a pause preserves completed work and blocks new requests. Finish with the customer retest, incident summary and runbook. |

Run the PostgreSQL xUnit suite and all Chromium tests at every checkpoint, keeping v1 and v2 in the suite.

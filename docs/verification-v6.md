# V6 verification

The local PostgreSQL suite passed 12 xUnit tests. Playwright passed 8 Chromium tests, including the v1 rollout and rollback and the v2 callback incident. Locked .NET restore succeeded and the app built with zero warnings and errors.

- `dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj -c Release --no-restore` verified that activation requires the latest passing UAT result. Pause blocked new approvals, applying an unused approval and starting a batch. The worker finished an already queued repair, and completed confirmations stayed intact. Cedar remained outside the pilot.
- `npm test` followed `JUN-201` from a missing callback through the saved UAT result, Juniper activation, approval and one confirmed booking. It checked that pause blocked a new approval through the UI and a direct API request. The handover read the confirmed booking from the portal API, and the customer retest showed the same confirmation timestamp. Cedar's support record and the existing rollout state were unchanged.

Follow the [recovery pilot runbook](recovery-pilot-runbook.md) for the operator walkthrough and customer retest. The separate [V5 receipt](verification-v5.md) records the checkpoint and restart observed in local Aspire.

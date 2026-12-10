# V5 verification

The local PostgreSQL xUnit suite passed 10 tests. Playwright passed 7 Chromium tests, including the v1 and v2 checks.

- `dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj -c Release --no-restore` verified an atomic batch approval, rejection of a stale batch with zero work queued, and durable work across worker instances.
- `npm test` stopped the ASP.NET Core process at the checkpoint and restarted it against the same schema. `JUN-301` stayed Applied, `JUN-302` resumed and applied, `JUN-303` stayed Duplicate, and `JUN-304` stayed Conflict. Cedar was unchanged.
- In local Aspire 17.0.0, one batch trace contained all four item decisions and both worker spans. Each worker span parented to its batch item. The first showed the checkpoint and the second showed the resumed item with a different worker ID. The conflict span had Error status.

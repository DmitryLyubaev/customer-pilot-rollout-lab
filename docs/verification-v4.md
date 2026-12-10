# V4 verification

Ran against local PostgreSQL. The .NET suite passed 8 tests and Playwright passed 6 Chromium tests, including v1 through v3.

- `dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj -c Release --no-restore` verified exact approval matching, stale rejection before queueing and before processing, idempotent apply, and a single confirmation when a callback arrived on either side of the repair. The original callback replay route rejected recovery events so it could not bypass a fresh review.
- `npm test` verified that the operator could review and approve the selected record, saw a 409 when a genuine callback made the earlier comparison stale, and applied a fresh approval for a second booking. The late callback left exactly one confirmation and Cedar's booking and support history stayed equal.

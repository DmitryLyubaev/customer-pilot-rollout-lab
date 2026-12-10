# V3 verification

Ran against local PostgreSQL and Chromium. The .NET suite passed 5 tests and Playwright passed 4, including the v1 and v2 checks.

- `dotnet test tests/PilotRollout.Tests/PilotRollout.Tests.csproj -c Release --no-restore` verified that Juniper's `JUN-201` was Pending while the matching snapshot was Confirmed. The callback and confirmation counts were zero. Repeating the comparison produced the same evidence and left the queue empty.
- `npm test` verified the operator comparison made one GET, displayed the snapshot version and observation time, and left both bookings, both support timelines and rollout state equal to their pre-comparison values. Cedar's direct comparison request returned 404.

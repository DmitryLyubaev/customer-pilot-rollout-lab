# Customer Pilot Rollout Lab

A fictional field-service team pilots a 2:00 pm local cutoff for same-day bookings. The lab shows how a failed acceptance case blocks rollout, how a passing revision is enabled for one account, and how the team verifies and rolls it back.

## Run locally

Install .NET 10 SDK, Node.js 24, and Docker with Compose v2. Run these commands from the checkout root.

```sh
docker compose up -d --wait
npm ci
npm run build
npm start
```

Open [the rollout screen](http://127.0.0.1:5080). On Windows, if Docker is installed in WSL, run `wsl.exe docker compose up -d --wait` from the checkout root. PostgreSQL listens on loopback port 15449. The demo uses disposable synthetic data and local database credentials.

## Walkthrough

1. Run UAT for the seeded UTC candidate. At 2:00 pm Sydney time, the result is **Eligible** and the expected result is **Closed**. Activation is unavailable.
2. Edit the time basis to **Account local time**, keep **14:00**, and save the new revision. Run UAT again. The cases check 1:59 pm and 2:00 pm during Sydney summer and winter, plus a next-day booking.
3. Activate the passing revision for Juniper Field Services. In **Verify booking eligibility**, select **Sydney 14:00 (December)** and check the two accounts. Juniper is **Closed** and Cedar Service Desk is **Eligible**.
4. Stop and restart `npm start` and refresh the page. Check that Juniper's active revision and the activation record are still present.
5. Roll back Juniper. Verify it is **Eligible** again at 2:00 pm. History shows the activation and restoration, the revision IDs, and their timestamps.

See the [customer rollout guide](docs/customer-rollout-guide.md) for the plain-English acceptance brief, rollout verification and rollback steps.

## Automated checks

With PostgreSQL running, install Chromium and run the suite. On Linux, use `npx playwright install --with-deps chromium` to install browser dependencies with it.

```sh
npx playwright install chromium
npm test
```

The two Chromium tests use the real ASP.NET Core app and PostgreSQL, with a new database schema per test. They check the failed candidate in the UI and through a direct activation request, then cover stale acceptance after an edit, exact revision activation, account isolation, server restart, and rollback history. GitHub Actions runs the same build and suite.

ASP.NET Core evaluates the same booking rule for the eligibility API and UAT. PostgreSQL stores immutable revisions, the current candidate, acceptance results, active revisions and rollout events. Activation checks the current candidate and its latest passing run in the same transaction that changes the active revision and writes history. Rollback restores the previous revision from the activation record.

Use `docker compose down` to stop PostgreSQL and keep the demo state. Use `docker compose down --volumes` to discard the local demo data and start again with the seeded candidate. Prefix either command with `wsl.exe` when running Docker through WSL.

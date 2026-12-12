# Five-minute Rivergum walkthrough

Start with `npm run demo` in the repository root. Allow time for the initial build. The command uses Docker Compose directly or through WSL on Windows. Keep this terminal open and use [Dispatch pilot](http://127.0.0.1:5080/#dispatch) and [Aspire](http://127.0.0.1:18888) in separate tabs. All visits and roles are simulated.

## Minute 1 | Find the bad mapping

Choose **Preview CSV** on the broken fixture. Point out the missing route, invalid zone and repeated North depot. Choose **Sydney mapping**, **Preview CSV**, **Save draft**, **Run preflight**, then **Compare examples**. The route exists, yet the December visit is an hour late. Brisbane expects 13:00 at 03:00 UTC on 8 December 2026. Sydney proposes 14:00. Both show 13:00 in July.

## Minute 2 | Agree and enable North

Repeat those steps with **Brisbane mapping**. Check both routes and all four times, then enter a reason such as “North route and visit times verified”. Choose **Approve North** as supervisor and **Activate North** as operator. South stays manual.

In **Customer bookings**, choose **Confirm visit** for `RG-N-101`. Use **Refresh bookings** until the job appears. Choose **Redeliver callback** for that visit. Confirm `RG-S-201` and refresh. Only one partner job should exist.

## Minute 3 | Find the lost reply

Confirm `RG-N-102`. Refresh until the booking is confirmed, dispatch is being checked, and the partner count shows two jobs. In **Support watch**, choose **Advance 299s**, then **Advance 1s**. One warning opens at five minutes. **Check alerts** keeps it at one. Copy the trace ID and locate **pilot.dispatch.send** in Aspire before restarting.

Type `restart` in the existing demo terminal. Wait for the app to listen again and reload the same page. Choose **Look up job** for `RG-N-102`. Refresh to see the original second job and the resolved alert. In Aspire, **pilot.dispatch.lookup** links to the earlier send. Its recovery span carries the existing job ID.

## Minute 4 | Block expansion

Confirm `RG-N-103` and refresh until it needs support. Choose **Reconcile North** and **Download CSV**. The [first report](evidence/before.csv) shows two matches and one conflict. North expects BNE-N and the partner recorded BNE-S. South is blocked. Choose **Refresh evidence** in support review and compare the fields. The link action is disabled.

## Minute 5 | Verify recovery with the customer

Choose **Partner corrects route**, then **Refresh evidence**. Check the job ID and matching fields, enter “Verified North route” and choose **Link matching job**. Choose **Reconcile North** again. The [second report](evidence/after.csv) has three matches, three distinct jobs and zero duplicates or unresolved exceptions. South is eligible for its own UAT and remains manual. Finish with the [supervisor retest](rivergum-support.md#supervisor-retest).

Type `quit` to stop the app. Run `docker compose stop` or `wsl.exe docker compose stop` to stop the lab containers and preserve the volume. Starting `npm run demo` again isolates the next presentation in a fresh schema.

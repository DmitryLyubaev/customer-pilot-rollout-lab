# Rivergum Mobile Repairs | North dispatch pilot

Rivergum is a fictional Brisbane repair business. Each eligible confirmation should give the dispatcher one job. When a reply goes missing, staff need a safe way to check the original job before sending anyone. South keeps booking manually until its supervisor separately approves it. All people, appointments and faults are simulated locally.

## Scope and design

The supervisor owns acceptance and the operator controls each depot. The partner owns its job records. A booking stays confirmed while dispatch is uncertain. The scheduled visit is a UTC instant. Both depots expect Brisbane wall time, including in December. Only confirmations during enabled intervals enter the automated cohort. Earlier visits stay with staff.

The booking transaction saves the proposed job beside the confirmation. A hosted worker delivers it across loopback HTTP to an independent PostgreSQL job book. A separate dispatcher process would allow independent deployments but adds setup to a local rehearsal. Separate transactions give this lab a real commit and a lost HTTP reply even within one process.

## Acceptance sequence

| Release | Check before proceeding |
| --- | --- |
| 1.0.0.6 | Preserve V6 and compare the embedded version with the file and browser from a different directory. |
| 1.0.0.7 | Reject bad depot rows together. Import both disabled depots and reopen the saved draft. |
| 1.0.0.8 | Block missing routes, incompatible versions and absent lookup. Invalidate checks on an edit. |
| 1.0.0.9 | Compare independent December and July examples. Correct a one-hour error and a wrong route without dispatching. |
| 1.0.0.10 | Record a reason and bind supervisor approval to the reviewed depot and evidence. Reject stale or unauthorised activation. |
| 1.0.0.11 | Confirm North once under concurrent redelivery. Check rollback, history, South and both existing accounts. |
| 1.0.0.12 | Drop a committed reply and restart. Look up before bounded retry. Preserve the original job ID. |
| 1.0.0.13 | Advance elapsed time across five minutes and verify one alert, trace continuity and resolution. |
| 1.0.0.14 | Compare conflicting fields. Require fresh evidence, a reason and one successful decision after partner correction. |
| 1.0.0.15 | Reconcile North before South approval. Pause one depot and retain unsent work for review. |
| 1.0.0.16 | Compare the same read-only snapshot on screen and in CSV. Check missing, extra, duplicate and unavailable records. |

The walkthrough tests a local integration and makes no estimate of customer savings.

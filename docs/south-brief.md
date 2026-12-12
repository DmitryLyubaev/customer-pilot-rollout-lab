# Rivergum South | Acceptance and design

“Can I send somebody else?” The supervisor wants a clear answer for each visit. If the original technician might already be travelling, keep the assignment and verify the field record first. This rehearsal uses local synthetic records and simulated roles only.

## Decision record

A notification-only design catches a gap when another message arrives. It misses a lost final departure. Use notifications for prompt updates and a ten-minute comparison with the dispatcher's current revision for silent loss. An unavailable lookup means Unknown. A missing record, an older revision and contradictory evidence require different investigations. Keep the existing five-minute dispatch alert independent.

The dispatcher owns technician, progress and immutable history. Every departure, arrival, completion or successful assignment change advances the same per-job revision by one. Progress follows Assigned → En route → On site → Completed. Changing the technician is legal only while Assigned. The job ID stays fixed. The portal owns bookings, the contiguous observed history and approval records. A confirmation or dispatch link alone cannot answer the supervisor's question.

Use the existing loopback HTTP boundary. Check current assignment before review, bind approval to technician, reason, mapping, South job and revision, and expire the review after 600 simulated seconds. A gap, quarantine, contradiction, outstanding operation or hold blocks a new change. Record intent before sending. The dispatcher checks again under a lock. Recover a lost reply by operation ID. Never resend an ambiguous change. History pages use a fixed upper bound. Commit a page and its checkpoint together. Wall time is reserved for process timeouts and telemetry.

## Acceptance sequence

| Releases | Staff exercise and proof |
| --- | --- |
| 17 to 21 | Prepare North through the existing services, retain manual 201, exercise legal technician transitions, reject the swapped mapping, require fresh approval and link 202 to 204. |
| 22 to 26 | Redeliver concurrently, reverse revisions 2 and 3, review an unknown code, compare at 599 and 600 seconds, then resume overlapping history pages across restart. |
| 27 to 31 | Race two claims, query the case through read-only stdio tools, expire a review, refuse a departure race on 203 and look up the committed assignment for 204. |
| 32 to 36 | Suspend after three failed checks, trace a restart, verify a case bundle offline, expose a technician swap despite equal totals, then retest, hold and withdraw automation. |

The South screen is opt-in. Juniper, Cedar, North and the original South dispatch workflow remain regression controls. Run the PostgreSQL and Chromium suites at every phase boundary. Check each version against its file, browser and API. An incomplete comparison cannot authorise continuation. Withdrawal keeps evidence and read access.

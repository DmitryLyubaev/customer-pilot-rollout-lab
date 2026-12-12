# South | Support runbook

Start with the booking reference. Ask who was expected, the displayed status and whether anyone has already departed. Do not dispatch a second technician to test the integration.

1. Open [South](http://127.0.0.1:5080/#south), refresh and find 202, 203 or 204. Compare booking status, dispatch link, technician, field revision, source and age. A confirmed booking alone tells you nothing about departure. The first pre-activation booking, 201, remains manual.
2. Claim the open case as Sam or Lee and record a synthetic handover note. Only the owner can add a note. The oldest open case appears first. Expand the booking's evidence timeline for event, trace and operation IDs.
3. From a second terminal run `npm run support -- RG-S-203` with the affected South reference. The local stdio client calls `get_job_timeline` and `explain_assignment_block`. Both read the portal's last observation. Run **Check now** in the portal for fresh partner evidence.
4. Use the matching action below. Finish with **Compare shift** and give the supervisor the retest from that same snapshot.

| Evidence | Next action |
| --- | --- |
| Missing update or revision gap | Keep the last contiguous state. Check the partner and **Recover history** until the checkpoint completes. Each page contains at most two events. After a restart resume in the same rehearsal. If history stays incomplete, retain the case. |
| Unmapped departure | Keep the event. Expand **Shadow check**, preview the TRAVEL correction against the supervisor log, obtain fresh approval, activate it and replay the affected visit. The same event must have one effect. |
| Unknown, absent, stale or contradictory | Unknown means unavailable. Retry the check when healthy. For absence verify the linked job. For an older revision request a fresh record. For conflicting evidence preserve both versions and escalate. Do not improvise a mapping or manually change the database. |
| Refused | The reviewed assignment changed before the partner applied it. Keep the original technician, check progress and explain the recorded refusal. |
| Checking or lost response | Preserve the original operation ID. Use **Look up change** even after a restart or hold. If the dispatcher cannot prove the result, leave the case open. Matching totals or a matching technician cannot substitute for the receipt. |
| Three failed South checks | South changes suspend. Keep receiving notifications and resolving outstanding operations. Run a healthy **Check now**, review exceptions, then record a supervisor reason to resume. Start new reviews for invalidated proposals. |

## Prove the decision

In [Aspire](http://127.0.0.1:18888), use the 204 timeline trace IDs. Find `south.assignment.send` and `south.partner.decision` with one operation and an Applied decision. After restart, `south.assignment.lookup` has a different trace and links to the original send span. Its child is `south.assignment.recovered`. Confirm one change and no further send. The dashboard is ephemeral. The operation and case history persist in PostgreSQL.

Use **Export case** in the timeline. Validate the downloaded file offline with `node scripts/check-case.mjs RG-S-204-case.json` from the checkout, substituting the file's actual path. The included manifest covers three UTF-8 sections. SHA-256 detects changes against the supplied manifest. It does not authenticate the author. The export omits free-text notes, reasons and raw payloads.

An incomplete read or a mismatched row blocks continuation. Use **Hold changes** during uncertainty. Roll back to supervised handling to withdraw automatic changes for this rehearsal. Keep already completed work. A desk refresh or action clears the previous report, download and decision reason. Select **Compare shift** again before handing over the results. Only the supervisor can continue against current evidence with a reason. The local role selectors and headers simulate permissions and are unsuitable for a public deployment.

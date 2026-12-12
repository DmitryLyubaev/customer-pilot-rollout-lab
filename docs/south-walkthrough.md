# South field pilot | Five-minute rehearsal

**Can I send somebody else?** If the original technician might be travelling, keep the assignment. Check the dispatcher's record before changing staff. The three visits, partner, roles and clock are local simulations.

## Start before the call

Use Node.js 24, .NET 10 and Docker Compose v2. From the checkout in PowerShell, WSL or Linux run `npm run south`. Allow time for the first image downloads and build. The launcher uses WSL Docker when Windows has no Docker CLI. Keep its terminal open.

Open [South](http://127.0.0.1:5080/#south) and [Aspire](http://127.0.0.1:18888) in **separate tabs**. Keep a second terminal at the checkout for support. Use fictional text only. **Prepare rehearsal** runs North confirmation, lookup and correction before South is active. Wait for **North 3/3**. Refresh resumes the rehearsal.

For an incident-only session choose **Open prepared incident** instead on a fresh launch. It scripts the same preparation, rejected and accepted mappings, supervisor sign-off, activation and confirmations. Ari has already departed silently. Start at **Advance 599s**.

## Show the supervisor

| Minute | Action and evidence |
| --- | --- |
| 1 | **Test swapped codes**. GO incorrectly shows Assigned, risking a second technician. **Test corrected codes**, enter a supervisor reason, **Approve South**, **Activate field pilot**, **Confirm three visits**. RG-S-201 stays manual. Note the three linked job numbers. |
| 2 | On **RG-S-202** expand **Simulate technician** and choose **Depart without notification**. **Advance 599s** shows no open case. **Advance 1s** exposes the missing update while the portal still shows Assigned. **Recover history** shows Ari en route on the same job. |
| 3 | On **RG-S-203**, open **Review assignment**, keep Dee, add a reason, **Preview change** and **Approve exact change**. Now choose **Simulate technician** and **Depart without notification** on 203. **Send approved change**. The partner refuses because Bea has departed. Run `npm run support -- RG-S-203` in the second terminal to explain why. |
| 4 | On **RG-S-204**, review, preview, approve and send the change to Dee **without** moving Cam. The partner commits and loses its reply. **Compare shift**, inspect the exception and **Download shift**. Open the 204 evidence timeline. Wait until Aspire shows **south.assignment.send** and **south.partner.decision** with this operation ID. Type `restart` in the original terminal. Wait for startup, refresh South and choose **Look up change** once. The original job now shows Dee. Verify the linked lookup in Aspire and export the 204 case. |
| 5 | **Compare shift** again and download the clean snapshot. Compare all three rows with the original job numbers. Read **Customer retest** and **Supervisor handover**. Enter a reason and **Continue South**. Rehearse **Hold changes** and then **Roll back to supervised**, giving a reason for each. Compare once more. History and receipt checks remain available. |

Do not resend 204. If the receipt is missing, keep the case open. A green comparison never expands the pilot. Rollback ends technician changes in this rehearsal. It leaves completed assignments and dispatch links intact.

Type `quit` to stop the app. Starting `npm run south` again gives a new isolated schema. Run `docker compose stop` to stop the containers, or `wsl.exe docker compose stop` from Windows with WSL Docker. The original North walkthrough still starts with `npm run demo`.

## Customer retest message

Please refresh the three bookings and compare the job numbers you recorded. Ari should be en route for 202. Bea should still be en route for 203. Dee should be assigned to 204 on its original job. Visit 201 stays manual. If anything differs, keep the current assignments and send support the booking reference and the displayed status. Please confirm the three matches before deciding whether to continue South.

The on-screen retest includes the actual job numbers for your run. See the [support runbook](south-support.md) and [local verification](south-verification.md).

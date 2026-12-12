# Rivergum dispatch recovery

## Operator runbook

1. Ask for the visit reference and depot. In **Dispatch pilot**, refresh customer bookings. Compare the booking status, dispatch status and partner job counts. A confirmed appointment can still need dispatch verification.
2. For an uncertain send, check **Support watch** for the oldest case, depot, elapsed time and trace ID. The local clock advances only through the demo controls. At five minutes an observation opens a warning. In Aspire, follow callback receipt, processing, confirmation and send. After restart the lookup span links back to the send.
3. Choose **Look up job**. If the send is in progress, wait and refresh. If the partner is unavailable, preserve the reference and check again when it recovers. Only a definitive absence on an active dispatch permits one more send under the same key. A second absence requires manual review. Verify the original job and confirmation count before arranging staff.
4. For a conflict, choose **Refresh evidence**. Compare the booking, depot, route and time. The simulated partner owns route correction. Refresh again after correction and record a reason before linking. A changed review or an already completed case requires a new check. Consult **Review history** for the decision.
5. If another assignment would be unsafe, pause the affected depot. Accepted sends may settle. Refresh and give the depot supervisor every **Held** reference for manual review. Check the partner before arranging a visit. Already completed jobs remain visible. A new supervisor decision and activation cover future confirmations only.
6. Run **Reconcile North** again. Escalate any missing, unexpected, duplicate or conflicting job to its listed owner. An incomplete partner read blocks expansion. South needs the full North sample, current preflight, its own passing visit examples, a supervisor reason and separate activation.

## Supervisor retest

> Please refresh the four visits. North visits 101, 102 and 103 should each show a different job. Check that 102 kept its original job after the lost reply and 103 kept its job when the route was corrected. South visit 201 should still be manual. Download the latest North comparison and confirm that all three routes are BNE-N. If an ID, route or status differs, give the depot and booking reference to support before assigning another technician.

The lab simulates a supervisor, operator and partner on loopback. Every fixture is fictional. A clean comparison informs the next pilot decision. It grants no automatic permission to dispatch South.

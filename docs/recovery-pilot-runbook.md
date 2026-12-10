# Missing callback recovery pilot

## Walk the incident from report to retest

1. Start the [local lab](../README.md#run-locally) with a fresh PostgreSQL schema and Aspire enabled. Keep that schema when restarting the app. In **Booking status**, check Juniper's `JUN-201`. It shows **Pending**. Check Cedar's `CED-204` as the control and note its confirmation and active revision in **Support timeline**.
2. Open **Callback recovery** and choose **Compare bookings**. Record the matching partner reference, snapshot version, partner status **Confirmed**, portal status **Pending**, and zero callback receipts for `JUN-201`.
3. Choose **Run recovery UAT** and verify the expected and actual results agree for a missing callback, an existing confirmation, a reference conflict and an existing callback. Choose **Activate recovery for Juniper** and verify the active UAT run ID in the pilot history.
4. Review and approve `JUN-201` and apply the approval. Refresh until the worker shows **Applied**. Find the same recovery event and attempt in **Support timeline**. Verify exactly one callback confirmation. If evidence changed, refresh the comparison and review the current records before deciding whether another approval is needed.
5. To include the interruption rehearsal, compare the batch fixtures, review the four rows, and choose **Approve batch and pause after first**. Refresh until **Interrupted**, then stop and restart the app with the same schema. Choose **Load last batch**. Verify `JUN-301` stayed Applied, `JUN-302` resumed, `JUN-303` was already confirmed, and `JUN-304` remains for investigation. Keep the conflicting references in the incident notes.
6. Choose **Pause recovery**. Confirm the audit history records the pause and completed work is still visible. Previously queued attempts can finish. Recheck Cedar and have Juniper choose **Check booking status** for `JUN-201` again. In **Callback recovery**, choose **Verify booking for handover** on the applied approval to read the current booking and display the incident summary and customer message. Close the incident after the customer sees **Confirmed**.

## Reconcile and trace

Use the approval event ID, worker attempt ID and trace ID to tie the comparison and resulting confirmation to the support timeline. In local Aspire, use the batch trace ID to inspect the four item decisions and both processing spans. The first worker span carries the checkpoint, and the second carries the resumed marker and a different worker ID. The conflict entry retains the snapshot and local references for investigation.

If the portal, partner or confirmation count disagrees, leave the pilot paused and preserve the comparison, approval, event ID and attempt history. Review the new evidence before authorising more work.

## Incident summary

Juniper's partner snapshot reported `JUN-201` as Confirmed. The portal showed Pending and had no callback receipt for the booking. An operator approved the matching snapshot evidence and the worker recorded one confirmation. Cedar's state was unchanged. New recoveries were paused after the verification, and the result remained visible.

## Customer retest message

> We reconciled booking JUN-201 with the partner's confirmation, and the portal now shows it as Confirmed. Please reopen JUN-201 and select **Check booking status**. Let us know if the same reference still shows Pending.

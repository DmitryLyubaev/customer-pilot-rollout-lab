# Juniper booking callback recovery

## Establish what happened

1. Ask the customer for the booking reference. In the lab use `JUN-104` under Juniper Field Services. Ask them to open **Booking status** and select **Check booking status**. Record that they saw Pending.
2. Search the same account and reference in **Support timeline**. Record the active rollout revision from **Booking rule revision**. Confirm that the receipt is present and its partner status is `BOOKED`. The HTTP 202 acknowledged storage for processing.
3. Read the delivery attempt. For this incident it shows **Failed**, `UNMAPPED_STATUS`, mapping revision 1 and zero recorded confirmations. Confirm that Cedar's booking and active rollout revision match their pre-incident values.

## Correct and reconcile

1. Select **Fix BOOKED mapping** for Juniper. Verify mapping revision 2 and the operator entry in **Mapping history**.
2. Choose **Replay original event** once. Refresh until the replay attempt shows **Applied**. Check the same event ID is still shown and the failed delivery remains in the history.
3. Verify the same booking shows **Confirmed** with one recorded confirmation. A further replay, including after restart, should show **Already applied** with the count still one. Check Cedar and the pilot cutoff revision again.
4. Have the customer select **Check booking status** on their original booking. Close the incident after they see **Confirmed**. If the replay fails or the reconciliation disagrees, pause further replay and keep the event and attempt history for investigation.

## Follow the trace in Aspire

Open [Aspire](http://127.0.0.1:18888) after starting the app with OTLP export as shown in the README. In **Traces**, use the receipt and replay trace IDs from the timeline. Allow a few seconds for the exporter to flush.

- The receipt trace has the callback HTTP span returning 202, the `pilot.callback.receive` span, and a child `pilot.callback.process` span with `UNMAPPED_STATUS`.
- The replay trace has `pilot.callback.replay` with a span link to the original receipt. The new process span has outcome **Applied** and uses mapping revision 2. Both traces carry the same event ID.
- In **Structured logs**, filter to the app and match the booking reference and event ID. Confirm the failed attempt warning and the successful replay information entry. The trace viewer is local. The support timeline and confirmation count are persisted in PostgreSQL.

The local verification used Aspire 17.0.0. Its telemetry API returned the 202 receipt, the failed worker span and the replay span link. The two worker spans had the expected parents, and both processing logs matched the original event ID and booking reference. The final reconciliation showed one confirmation.

## Customer update after verification

> We corrected how the partner's booking status is handled and verified that booking JUN-104 is confirmed. Please reopen the booking and select **Check booking status**. You should see **Confirmed** on the same reference.

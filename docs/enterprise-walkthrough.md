# Kestrel enterprise pilot walkthrough

Use Node.js 24, .NET 10, Python 3.14 and Docker Compose v2. On Windows, the launcher uses WSL Docker when the Windows Docker CLI is unavailable. From the checkout run:

```powershell
npm run enterprise-demo
```

Open the [enterprise desk](http://127.0.0.1:5080/#enterprise), [Aspire](http://127.0.0.1:18888) and [Grafana](http://127.0.0.1:13030/d/kestrel-operations/kestrel-operations) in separate tabs. Initial dependency setup may take a few minutes. The local demo uses a disposable PostgreSQL schema and synthetic personas.

| Command in the launcher | Result |
| --- | --- |
| `prepare` | Apply the Harbour fixture cutover, sign its KR-042 review and leave Ridge on legacy with its known blocker. |
| `restart` | Restart the application and Worker and keep the current schema. Wait for the linked trace checkpoint first. |
| `reset` | Start the application against a new synthetic schema. Open a fresh browser session. |
| `quit` | Stop the launcher processes and its named Compose services. |

To start already prepared, use `npm run enterprise-demo -- --prepare`. To stop just the named Compose services afterward, use `npm run enterprise-demo -- --stop`. The launcher retains the named volume for later inspection.

## 90-second incident

1. Start prepared. In Harbour **Operations**, open **Local failure exercise** and choose **Lost after commit**. Go to **Review queue**, select **Partner**, and open **KR-042**.
2. Choose **Release report** once. Copy **Original operation ID** and check that the receipt is unverified. In Aspire, wait for the release span for that operation to show **Committed** and its Worker span on the same trace.
3. Type `restart`. Reopen **KR-042** in a fresh browser session, enter the original operation ID, and choose **Look up release receipt**. Check that the case shows one durable receipt and the verification message names its revision. Aspire shows a new lookup trace linked to the original committed span.

## Five-minute customer handover

1. **Agree on the hold.** Start from a fresh fixture. In Harbour **Cutover readiness**, check readiness for the ambiguous owner and the unresolved discovery decision. Open **Legacy mapping**, set `"amountColumn": "forecast"` in the mapping JSON, and choose **Save mapping**. In **Cutover readiness**, choose **Run parallel comparison**. Check that KS-042 and KS-043 move from A$120 and A$80 in legacy to A$100 and A$100 in the candidate. Both pairs total A$200. The [cutover runbook](enterprise-cutover.md) covers the manual forecast switch and rollback.
2. **Prepare the signed workflow.** Type `prepare`. The launcher restores the gross mapping, resolves the Harbour intake hold, runs readiness and parallel comparison, freezes its legacy cohort, records UAT and GO, then imports and signs KR-042. Harbour is on **Pilot**. Ridge and Plains remain on **Legacy**.
3. **Diagnose the lost reply.** Perform the release step from the 90-second incident. In **Investigate a case**, enter “Harbour KR-042 lost reply for operation” followed by its original ID and choose **Read scoped evidence**. The diagnosis cites the original committed receipt. Open the customer and technical drafts. They need human review.
4. **Verify recovery with the customer.** Restart after the Aspire checkpoint and look up the same operation. In **Operations**, select **Normal** as the partner response. Under **Synthetic service observations**, record **Normal**. Enter a retest note and choose **Resolve after retest**. Download the incident report. Ask the customer to reopen KR-042 and confirm the displayed verified receipt and revision.
5. **Decide on expansion.** In Harbour **Adoption**, choose **Check expansion acceptance** and download the GO report. Switch to Ridge and show HOLD even with all cohort imports present. In **Cutover readiness**, keep source KS-042 and **Provide fee dependency**, then choose **Correct source row**. Rerun readiness and the parallel comparison, import the updated mapped cases, return to **Adoption** and check expansion acceptance. Ridge is eligible and remains on legacy until an exact trial and explicit partner decision authorise the separate cutover steps. Plains stays on legacy.

If the original receipt is missing, keep the hold and verify the selected unit, case, revision and operation. The earlier receipt belongs to its own operation. A known pre-send outage offers **Retry original unsent release** after the partner is available. The current outage budget is two failed attempts for that operation.

[Onboarding evidence](enterprise-v79-verification.md) · [Support evaluation](enterprise-evaluation.md) · [Recovery evidence](enterprise-v93-verification.md) · [Expansion decision](enterprise-adoption.md) · [Scripted usability results](enterprise-study.md)

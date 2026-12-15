# Rivergum billing pilot walkthrough

Use Node.js 24, .NET 10 and Docker Compose v2. Start from the checkout in PowerShell, WSL or Linux.

```sh
npm run billing
```

The launcher uses WSL Docker on Windows when the native Docker CLI is absent. First use builds the Laravel image and installs locked dependencies. Open the [finance desk](http://127.0.0.1:5080/#billing) and [Aspire dashboard](http://127.0.0.1:18888) in separate tabs. Keep the launcher terminal open. Select **Prepare completed visits** and wait for **Three visits prepared**. Three new appointments use the existing booking confirmation, dispatch worker and technician history through Completed.

## 90-second incident path

1. Select **Compare faulty preview**. Point to the two A$200 totals, the swapped A$80 and A$120 amounts and **Hold release**. Visit FIN-103 is a warranty exclusion. Select **Download comparison evidence** to save those same rows, the comparison mode and the evidence fingerprint.
2. Explain the positional join. The simulated billing lines arrived in a different order from the approved work orders. The stable visit IDs show which amount belongs to each payer.
3. Select **Check warranty UAT** to show the supervisor's zero-dollar exclusion rule, then **Compare corrected preview**. A$120 is back on payer A and A$80 is back on payer B. **Eligible for review** means the shadow comparison has cleared. The register is empty at this point.

## Five-minute engineering rehearsal

| Minute | Action and evidence |
| --- | --- |
| 1 | Run the incident path above. Compare the row results with the independent approved work orders. |
| 2 | Select FIN-101, **Approve reviewed invoice**, **Activate selected visit**, then **Issue invoice** with **Lose reply after commit** checked. The portal shows Unresolved. **Reconcile invoice register** shows HOLD even though Laravel has one invoice. Note the operation ID. |
| 3 | In the Aspire tab wait for `billing.invoice.issue` and its Laravel child `billing.partner.issue` with the same operation and the Committed outcome. Type `restart` in the launcher. Refresh the finance tab and select **Look up original receipt** once. Verify the original invoice ID and a distinct lookup trace linked to the original issue span. |
| 4 | Select **Compare corrected preview** again. Select FIN-102, approve, activate and issue with **Lose reply after commit** unchecked. Select **Reconcile invoice register**. Check GO, three visits, two invoices, one warranty exclusion, A$200.00, zero duplicates and zero open discrepancies. Select **Record customer retest** after checking both IDs and amounts. |
| 5 | Choose **Disable new billing** and reconcile again. The gate holds and the two receipts remain. Show the decision log. If time permits, start the 10,000-visit batch, compare one page and restart. Open the same batch and compare remaining pages to see 50 discrepancies and HOLD. |

Lookup resolves uncertainty without sending another issue. If the receipt cannot be verified, retain the hold and use the [operator runbook](billing-support.md). From a second terminal run `npm run billing-support -- rivergum FIN-101` for read-only evidence. To reproduce the labelled performance comparison, run `npm run --silent billing:benchmark` while the launcher is active.

To rehearse again, type `quit` in the launcher and run `npm run billing` again. This starts a new disposable PostgreSQL schema and matching empty billing run. Use `restart` to preserve the current run. The original South and North commands remain available. The rehearsal needs no billing credentials or hosted service.

# Finance pilot support runbook

1. Ask the caller for provider, visit, expected payer and amount. Compare the approved work-order revision, completion and partner preview. Keep mismatched, missing, duplicate and unexpected rows on hold even if the totals agree.
2. If the portal shows Unresolved, copy the **original operation ID**. Choose the provider and **Check for aged receipts**. Select your operator persona and claim the matching incident. The last confirmed timestamp describes recorded intent. It does not establish a partner invoice.
3. If the partner is unavailable, choose **Pause new invoices** with a reason. Look up the original receipt from the invoice desk. Do not issue again. Wait for an exact match on visit, payer, amount, currency, revision, mapping and operation. A missing or contradictory result stays open for escalation. Use the evidence panel or `npm run billing-support -- rivergum FIN-101` for the saved facts.
4. On a fresh browser session select the same provider and operator persona. The saved attempt is visible on the desk. **Look up original receipt** recovers the original invoice ID. Check the case resolved and the register still has one invoice for the operation. Run the corrected comparison and check the supervisor's release decision before allowing a new issue.
5. Retest with the customer by reading both invoice IDs, payer and amount from the reconciled register. Confirm the warranty visit is excluded. Record the customer retest and approval in the decision log. During rollback, disable new issues and retain prior receipts and read access.

**Customer update while unresolved**

We recorded the request for FIN-101 and are checking the original operation with the billing partner. Release is on hold until we can verify the receipt. Please send the visit reference and any invoice ID you see.

**Customer retest after recovery**

Please check A$120.00 for payer A on FIN-101 and A$80.00 for payer B on FIN-102. Both should show the original invoice references. FIN-103 is covered by warranty and is excluded. Flag any difference before releasing further invoices.

The draft action uses four deterministic offline outcomes and requires operator review. None of the available tools sends the draft. The simulation does not establish any movement of money.

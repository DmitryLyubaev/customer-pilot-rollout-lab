# Rivergum finance pilot brief

> Yesterday's dispatch total and billing total agree. Why did the wrong customer get charged, and can I release today's invoices?

The rehearsal reproduces the reported symptom with invoice previews. The exercise holds every faulty preview before any customer invoice is issued. Rivergum and Wattle are fictional.

| Visit | Approved payer and amount | Faulty preview | Customer impact |
| --- | --- | --- | --- |
| FIN-101 | A · A$120.00 | A · A$80.00 | Customer A would be undercharged by A$40.00 |
| FIN-102 | B · A$80.00 | B · A$120.00 | Customer B would be overcharged by A$40.00 |
| FIN-103 | Warranty · A$0.00 | Excluded | Warranty stays outside invoice release |
| Total | A$200.00 | A$200.00 | Hold for two row discrepancies |

The supervisor confirms the approved work order owns payer, final amount and currency. The dispatcher owns completion. A confirmed appointment alone is insufficient. Release requires a contiguous field history through Completed, a matching preview and supervisor approval of the exact version and row. Another pilot visit requires its own approval. Preserve the original business obligation and receipt if the partner response is missing.

**Simulated UAT change.** At the first review the supervisor rejected even a zero-dollar warranty invoice. The UAT drill deliberately inserts the zero preview and requires a hold. The corrected workflow excludes the row and shows why.

AUD integer cents are final values in the synthetic work orders. The local issue endpoint records simulated invoices. Payment, tax, legal accounting policies and commercial rollout require a separate design. Open customer questions for a production discovery session include partial work, amendments after issue and the escalation SLA when a receipt cannot be verified.

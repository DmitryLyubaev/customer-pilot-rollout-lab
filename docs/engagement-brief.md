# Wattle Ledger pilot brief

Wattle Ledger is a fictional practice moving work in progress out of a spreadsheet. The partner asks which conclusions still stand when a supporting schedule changes after sign-off. The report stays on hold until reviewers clear the affected work and the partner signs the current revision.

| Discovery question | Assumption used in the lab |
| --- | --- |
| Who prepares, reviews and releases? | A preparer attaches schedules and submits work. The assigned independent reviewer approves each conclusion. A partner signs and releases. The partner can reassign overdue work. |
| How can we tell which evidence drove a decision? | The approved schedule ID, revision and digest are recorded with each decision. Spreadsheet status is retained as history. |
| What happens when a schedule changes or its dependencies are missing? | Reopen the reviews that depend on the changed schedule. Carry fee approval forward when F1 is unchanged. If dependency information is missing, hold for manual review. |

The synthetic source has three rows. Two engagements import and one ambiguous row is held with a reason. Importing it again leaves the same two engagements. WL-042 is the working case and WL-043 is the control.

For WL-042, the two cash allocations change from A$120 and A$80 to A$100 and A$100. The total remains A$200. A line-level comparison exposes both changes and explains why cash and bank reconciliation reopen. Fee review remains approved against F1. The old sign-off is preserved as superseded.

React sends typed requests through a local Hono Worker. ASP.NET Core resolves team and simulated role, checks evidence and stores decisions and receipts transactionally in PostgreSQL. The Worker composes comparison evidence. PostgreSQL owns the durable outcome. The pilot uses fictional personas and synthetic evidence throughout.

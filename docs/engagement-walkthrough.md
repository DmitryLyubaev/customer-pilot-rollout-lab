# Engagement review walkthrough

From the repository root, use Node.js 24, .NET 10 and Docker Compose v2.

```powershell
npm run review-demo
```

This starts PostgreSQL, Aspire, local Wrangler and the app. Open [Review Workspace](http://127.0.0.1:5080/#review) and [Aspire](http://127.0.0.1:18888) in separate tabs. Use `restart` in that terminal to restart the app with the same disposable schema. A fresh invocation creates a clean review workspace. Use `quit` to stop the local app and Worker.

## 90-second incident

Prepare the initial review using step 1 below. Show the three approved tasks and current revision 1 sign-off. Replace B1 as the preparer. The two allocation lines change even though the total remains A$200. Cash and reconciliation reopen. F1 fee review stays approved and the partner sign-off becomes superseded. Release is held. Use the evidence explanation and the before-and-after views to point to B1, B2 and F1. [Before](evidence/engagement/before.png) · [Comparison](evidence/engagement/comparison.png)

## Five-minute rehearsal

1. As Wattle's **Preparer**, dry-run the default spreadsheet. Check three input rows, two accepted and one held. Import it twice and confirm zero new cases on the second import. Open **WL-042** and select **Load baseline schedules**. Submit Cash review, Bank reconciliation and Fee review. To demonstrate a stale tab, open WL-042 in a second Workspace tab as **Reviewer Sam** at this point and leave it open. In the first tab, switch to **Reviewer Sam** and approve all three, then switch to **Partner** and record sign-off.
2. In the first tab, as the preparer, select **Replace bank schedule with B2**. Check both changed lines, the A$200 total, two reopened tasks, unchanged F1 approval and the superseded sign-off. The old tab's approval attempt is refused. The other engagement, WL-043, retains its state.
3. Submit the two reopened reviews. As **Partner**, advance the team clock by 35 minutes. Select **Go to overdue review**, then reassign Cash review to Lee. As **Reviewer Lee**, approve Cash review. As **Reviewer Sam**, approve Bank reconciliation. As **Partner**, sign revision 2.
4. Check **Lose release reply after commit**, select **Release report**, and copy **Original operation ID**. Wait for the unverified receipt message. In the Aspire tab, find the original trace containing `engagement.worker` and `engagement.release`. Confirm the API span records an error response and `review.outcome=Committed` before typing `restart` in the original terminal.
5. Open a fresh Workspace tab and open WL-042. Paste the original operation ID and select **Look up release receipt**. Confirm revision 2 and one durable receipt. Aspire shows a separate lookup trace linked to the original release. Recheck the same receipt with the customer. Finish with the [support runbook](engagement-support.md) and show which evidence was approved again.

Optional second-team checkpoint. Switch to Banksia Ledger, import its fixture and prepare WL-042 through sign-off. **Run team UAT** and then **Enable team pilot** as Partner. Release once and then pause new releases. The existing receipt remains available and Wattle is unchanged. Look at **Read team measures** in the queue for simulated workflow counts.

Optional support read, while the demo is running.

```powershell
npm run review-support -- wattle WL-042
```

The local MCP client reads team-scoped evidence and returns a rules-only summary alongside a deterministic simulated draft. Review it before using the wording with a customer.

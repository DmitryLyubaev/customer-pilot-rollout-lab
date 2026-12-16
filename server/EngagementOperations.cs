using System.Diagnostics;

internal sealed record ReviewClock(int Minutes);
internal sealed record ReviewReassign(string Task,int Version,string To,string Reason);
internal sealed record ReviewPilot(string Action,Guid? Uat);
internal sealed record ReleaseEngagement(int Revision,Guid SignOff,Guid Operation,bool LoseReply=false);
internal sealed record ReviewUat(Guid Id,string Team,string Pack,DateTimeOffset At,string Actor,string[] Checks);
internal sealed record EngagementIssue(EngagementReceipt? Receipt, bool Created, bool ReplyLost = false, int Delay = 0, string? Hold = null);
internal sealed record EngagementReceipt(Guid Id,Guid Operation,int Revision,Guid SignOff,string Digest,
    DateTimeOffset At,string Actor,string? Traceparent);

internal sealed partial class EngagementStore
{
    internal Task<DateTimeOffset> Advance(string team,int minutes,string actor)
    {
        EngagementActor.InTeam(team,actor,"partner");
        if (minutes is <1 or >10080) throw new EngagementError("invalid_clock","Advance the simulated clock between 1 and 10,080 minutes.",400);
        return Change(team,state =>
        {
            state.Now=state.Now.AddMinutes(minutes);
            foreach(var row in state.Cases)
            foreach(var task in row.Tasks.Where(t=>t.State!="Approved"))
            {
                if (state.Now >= row.Due.AddMinutes(-30) && !row.History.Any(e=>e.Task==task.Id && e.Action=="Reminder"))
                    Record(state,row,"Reminder",task.Id,"clock","Review due within 30 simulated minutes");
                if (state.Now >= row.Due && !row.History.Any(e=>e.Task==task.Id && e.Action=="Escalate"))
                    Record(state,row,"Escalate",task.Id,"clock","Overdue review needs partner attention");
            }
            return state.Now;
        });
    }

    internal Task<EngagementTask> Reassign(string team,string id,ReviewReassign input,string actor)
    {
        EngagementActor.InTeam(team,actor,"partner");
        EngagementActor.InTeam(team,input.To,"reviewer");
        Reason(input.Reason);
        return Change(team,state =>
        {
            var row=Case(state,id);
            var task=Task(row,input.Task);
            if (task.Version!=input.Version) throw new EngagementError("stale_review","The assignment changed. Refresh the review.");
            if (state.Now<row.Due || task.State=="Approved" || Assignee(team,task)==input.To || input.To==task.SubmittedBy)
                throw new EngagementError("invalid_reassignment","Choose a different eligible reviewer for overdue open work.");
            task.Assignee=input.To;
            task.Version++;
            Record(state,row,"Reassign",task.Id,actor,input.Reason,References(row,task));
            return task;
        });
    }

    internal Task<ReviewUat> Uat(string team,string actor)
    {
        EngagementActor.InTeam(team,actor,"partner");
        RequireLegacyPilot(team);
        return Change(team,state =>
        {
            var pack=Pack(Case(state,"WL-042"));
            var control=Case(state,"WL-043");
            if (control.Tasks.All(t=>t.State=="Approved"))
                throw new EngagementError("control_invalid","Keep the UAT control open for the blocked-release check.");
            var foreign = team=="wattle" ? "banksia-partner" : "wattle-partner";
            try
            {
                EngagementActor.InTeam(team,foreign,"partner");
                throw new EngagementError("scope_invalid","Another team was allowed in.");
            }
            catch (EngagementError error) when(error.Status==403) { }
            var result=new ReviewUat(Guid.NewGuid(),team,pack.Digest,state.Now,actor,
                ["Complete review pack","Incomplete control blocked","Foreign persona denied"]);
            state.Uat=result;
            return result;
        });
    }

    internal Task<bool> Pilot(string team,string action,Guid? uat,string actor)
    {
        EngagementActor.InTeam(team,actor,"partner");
        RequireLegacyPilot(team);
        return Change(team,state =>
        {
            if (action=="pause") state.Paused=true;
            else if (action=="enable")
            {
                if (state.Uat==null || state.Uat.Id!=uat || state.Uat.Pack!=Pack(Case(state,"WL-042")).Digest)
                    throw new EngagementError("fresh_uat_required","Complete team UAT against the current review pack.");
                state.Activated=true;
                state.Paused=false;
            }
            else throw new EngagementError("invalid_pilot_action","Choose pause or enable.",400);
            var row=Case(state,"WL-042");
            Record(state,row,action=="pause"?"Pause team releases":"Enable team releases",null,actor,
                action=="pause"?"New releases held":"Current team UAT accepted");
            return true;
        });
    }

    private static void RequireLegacyPilot(string team)
    {
        if (EnterpriseStore.IsUnit(team))
            throw new EngagementError("enterprise_scope", "Use the enterprise cutover gate.");
    }

    internal async Task<EngagementReceipt> Release(string team,string id,ReleaseEngagement input,string actor,string? traceparent) =>
        (await Issue(team,id,input,actor,traceparent)).Receipt ??
            throw new EngagementError("release_held", "Release stayed held.");

    internal Task<EngagementIssue> Issue(string team,string id,ReleaseEngagement input,string actor,string? traceparent)
    {
        EngagementActor.InTeam(team,actor,"partner");
        if (input.Operation==Guid.Empty) throw new EngagementError("operation_required","Use an operation ID for release.",400);
        return Change<EngagementIssue>(team,state =>
        {
            var row=Case(state,id);
            var enterprise = state.Enterprise;
            if (enterprise?.ExerciseAttempts.Any(item => item.Operation == input.Operation &&
                (item.Reference != id || item.Revision != input.Revision || item.SignOff != input.SignOff)) == true)
                return new(null, false, Hold: "stale_operation");
            var prior=state.Cases.SelectMany(c=>c.Receipts.Select(r=>(Case:c.Id,Receipt:r)))
                .FirstOrDefault(pair=>pair.Receipt.Operation==input.Operation);
            if (prior.Receipt!=null)
                return prior.Case==id && prior.Receipt.Revision==input.Revision && prior.Receipt.SignOff==input.SignOff
                    ? Existing(prior.Receipt) : throw new EngagementError("stale_operation","That operation belongs to another release.");
            var equivalent=row.Receipts.SingleOrDefault(r=>r.Revision==input.Revision && r.SignOff==input.SignOff);
            if (equivalent!=null) return Existing(equivalent);
            if (state.Paused || team!="wattle" && !state.Activated)
                throw new EngagementError("release_paused","New releases are held for this team.");
            EnterpriseStore.RequireCurrentSource(state, row);
            var signoff=row.SignOffs.SingleOrDefault(s=>s.Id==input.SignOff && s.Revision==row.Revision);
            if (input.Revision!=row.Revision || signoff==null || signoff.Digest!=Pack(row).Digest)
                throw new EngagementError("stale_sign_off","Record a fresh partner sign-off before release.");
            if (enterprise is not null && row.Receipts.Any(previous => enterprise.ReceiptPending(previous.Operation)))
                return new(null, false, Hold: "unverified_receipt");
            if (enterprise is not null && EnterpriseStore.HoldExercise(state, enterprise, row, input, actor) is { } hold)
                return new(null, false, Hold: hold);
            var replyLost = input.LoseReply || enterprise?.Exercise.Mode == "lost";
            var delay = enterprise?.Exercise.Mode == "slow" ? EnterpriseStore.SlowMilliseconds : 0;
            var receipt=new EngagementReceipt(Guid.NewGuid(),input.Operation,row.Revision,signoff.Id,signoff.Digest,state.Now,actor,traceparent);
            row.Receipts.Add(receipt);
            if (enterprise is not null)
            {
                row.UnsentRelease = null;
                if (replyLost) enterprise.LostReplies.Add(receipt.Operation);
                if (delay > 0) enterprise.DelayedResponses.Add(receipt.Operation);
                if (replyLost || delay > 0) row.PendingReceiptOperation = receipt.Operation;
                if (replyLost || delay > 0 || enterprise.ExerciseAttempts.Any(attempt => attempt.Operation == input.Operation))
                    EnterpriseStore.RecordExercise(state, enterprise, id, input, actor,
                        replyLost ? "Committed with lost reply" : delay > 0 ? "Slow response after commit" : "Committed after retry");
            }
            Record(state,row,"Release",null,actor,"Synthetic receipt " + receipt.Id,signoff.Evidence);
            return new(receipt,true,replyLost,delay);

            EngagementIssue Existing(EngagementReceipt existing) => enterprise?.ReceiptPending(existing.Operation) == true
                ? new(null, false, Hold: "unverified_receipt") : new(existing, false);
        });
    }

    internal async Task<EngagementReceipt> Receipt(string team,string id,Guid operation,string actor)
    {
        EngagementActor.InTeam(team,actor);
        var snapshot = await Read(team);
        var receipt = Case(snapshot,id).Receipts.SingleOrDefault(r=>r.Operation==operation) ??
            throw new EngagementError("outcome_unknown","The original release outcome is unknown. Keep the hold and retry lookup.",404);
        if (snapshot.Enterprise?.ReceiptPending(operation) == true)
            await VerifyResponse(team, id, operation, actor, "Verified original receipt");
        return receipt;
    }

    internal Task<bool> VerifyResponse(string team, string id, Guid operation, string actor, string outcome) =>
        Change(team, workspace =>
        {
            if (workspace.Enterprise is not { } state || !state.ReceiptPending(operation)) return false;
            var row=Case(workspace,id);
            if (!row.Receipts.Any(receipt => receipt.Operation == operation)) return false;
            state.ReceiptVerifications.Add(operation, workspace.Now);
            state.ReceiptVerifiers.TryAdd(operation, actor);
            if (row.PendingReceiptOperation == operation) row.PendingReceiptOperation = null;
            EnterpriseStore.IncidentRecovery(state, workspace.Now, actor, id, operation, outcome);
            return true;
        });
}

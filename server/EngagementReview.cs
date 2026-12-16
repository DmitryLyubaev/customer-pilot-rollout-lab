internal sealed record TaskReview(string Task,int Version,EvidenceRef[] Evidence,string Reason);
internal sealed record ReviewSignOff(int Revision,string Reason);


internal sealed partial class EngagementStore
{
    internal Task<EngagementTask> Submit(string team,string id,TaskReview input,string actor)
    {
        EngagementActor.InTeam(team,actor,"preparer");
        Reason(input.Reason);
        return Change(team,state =>
        {
            var row=Case(state,id);
            var task=Task(row,input.Task);
            var evidence=MatchReview(row,task,input);
            if (task.State is "Approved" or "Submitted")
                throw new EngagementError("review_in_progress","Open a current task before submitting it.");
            task.State="Submitted";
            task.Version++;
            task.SubmittedBy=actor;
            task.SubmittedEvidence=evidence;
            Record(state,row,"Submit",task.Id,actor,input.Reason,evidence);
            return task;
        });
    }

    internal Task<EngagementTask> Approve(string team,string id,TaskReview input,string actor)
    {
        EngagementActor.InTeam(team,actor,"reviewer");
        Reason(input.Reason);
        return Change(team,state =>
        {
            var row=Case(state,id);
            var task=Task(row,input.Task);
            var evidence=MatchReview(row,task,input);
            if (actor != Assignee(team,task) || actor == task.SubmittedBy)
                throw new EngagementError("forbidden","An independent assigned reviewer must approve this task.",403);
            if (task.State!="Submitted" || !task.SubmittedEvidence.SequenceEqual(evidence))
                throw new EngagementError("stale_review","Ask the preparer to submit current evidence.");
            task.State="Approved";
            task.Version++;
            task.Approval=Record(state,row,"Approve",task.Id,actor,input.Reason,evidence).Id;
            return task;
        });
    }

    internal Task<EngagementSignOff> SignOff(string team,string id,ReviewSignOff input,string actor)
    {
        EngagementActor.InTeam(team,actor,"partner");
        Reason(input.Reason);
        return Change(team,state =>
        {
            var row=Case(state,id);
            if (input.Revision!=row.Revision) throw new EngagementError("stale_revision","Review the current evidence revision.");
            var pack=Pack(row);
            var current=row.SignOffs.LastOrDefault(s=>s.Revision==row.Revision && s.Digest==pack.Digest);
            if(current!=null) return current;
            var signoff=new EngagementSignOff(Guid.NewGuid(),row.Revision,pack.Digest,actor,state.Now,input.Reason.Trim(),pack.Approvals,pack.Evidence);
            row.SignOffs.Add(signoff);
            Record(state,row,"Sign off",null,actor,input.Reason,pack.Evidence);
            return signoff;
        });
    }

    internal static EngagementTask Task(EngagementCase row,string id) => row.Tasks.SingleOrDefault(t=>t.Id==id) ??
        throw new EngagementError("task_missing","Review task unavailable in this engagement.",404);

    internal static string Assignee(string team,EngagementTask task) => task.Assignee ?? team+"-sam";

    private static EvidenceRef[] MatchReview(EngagementCase row,EngagementTask task,TaskReview input)
    {
        var current=References(row,task);
        if (current==null) throw new EngagementError("manual_review","Evidence dependencies are incomplete. Keep the report on hold.");
        if (task.Version!=input.Version || input.Evidence==null || !input.Evidence.SequenceEqual(current))
            throw new EngagementError("stale_review","Evidence or assignment moved. Open the current task.");
        return current;
    }

    private static (string Digest,Guid[] Approvals,EvidenceRef[] Evidence) Pack(EngagementCase row)
    {
        var evidence=new List<EvidenceRef>();
        var approvals=new List<Guid>();
        if (row.Tasks.Count==0) throw new EngagementError("incomplete_review","A sign-off requires a complete review pack.");
        foreach(var task in row.Tasks.OrderBy(t=>t.Id,StringComparer.Ordinal))
        {
            var refs=References(row,task);
            var approved=row.History.SingleOrDefault(e=>e.Id==task.Approval && e.Action=="Approve");
            if (task.State!="Approved" || refs==null || approved==null || !approved.Evidence.SequenceEqual(refs))
                throw new EngagementError("incomplete_review","All current reviews must be complete before partner sign-off.");
            approvals.Add(approved.Id);
            evidence.AddRange(refs);
        }
        var distinct=evidence.Distinct().OrderBy(d=>d.Schedule,StringComparer.Ordinal).ToArray();
        return (Digest(new { row.Id,row.Revision,Approvals=approvals,Evidence=distinct }),approvals.ToArray(),distinct);
    }

    private static EngagementDecision Record(EngagementWorkspace state,EngagementCase row,string action,
        string? task,string actor,string reason,EvidenceRef[]? evidence=null)
    {
        var decision=new EngagementDecision(Guid.NewGuid(),action,task,actor,state.Now,reason.Trim(),evidence ?? []);
        row.History.Add(decision);
        return decision;
    }
}

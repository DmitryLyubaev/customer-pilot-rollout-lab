using System.Diagnostics;

internal sealed record ReviewClock(int Minutes);
internal sealed record ReviewReassign(string Task,int Version,string To,string Reason);
internal sealed record ReviewPilot(string Action,Guid? Uat);
internal sealed record ReleaseEngagement(int Revision,Guid SignOff,Guid Operation,bool LoseReply=false);
internal sealed record ReviewUat(Guid Id,string Team,string Pack,DateTimeOffset At,string Actor,string[] Checks);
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

}

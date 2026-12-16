internal sealed record EngagementMeasures(int Started,int Completed,int Rework,int Open,int Abandoned,
    int Decisions,double? MeanDecisionSeconds,int InactivityHours);

internal sealed partial class EngagementStore
{
    internal async Task<EngagementMeasures> Measures(string team)
    {
        var state=await Read(team);
        var started=0;
        var completed=0;
        var rework=0;
        var open=0;
        var abandoned=0;
        var durations=new List<double>();
        foreach(var row in state.Cases)
        foreach(var task in row.Tasks)
        {
            var events=row.History.Where(e=>e.Task==task.Id &&
                e.Action is "Submit" or "Approve" or "Reopened" or "Manual review" or "Reassign").ToArray();
            if (!events.Any(e=>e.Action=="Submit")) continue;
            started++;
            if (task.State=="Approved") completed++;
            else if (state.Now-events.Last().At>=TimeSpan.FromHours(24)) abandoned++;
            else open++;
            rework+=events.Count(e=>e.Action=="Reopened");
            DateTimeOffset? submitted=null;
            foreach(var entry in events)
            {
                if (entry.Action=="Submit") submitted=entry.At;
                if (entry.Action=="Approve" && submitted is DateTimeOffset begin)
                {
                    durations.Add((entry.At-begin).TotalSeconds);
                    submitted=null;
                }
            }
        }
        return new(started,completed,rework,open,abandoned,durations.Count,
            durations.Count>0 ? durations.Average() : null,24);
    }
}

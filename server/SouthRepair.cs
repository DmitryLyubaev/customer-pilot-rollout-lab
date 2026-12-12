internal sealed record HistoryRequest(string Reference, bool Overlap = false, bool Omit = false);

internal sealed partial class FieldVisit
{
    public FieldEvent? RepairThrough { get; set; }
    public bool RecoveredHistory { get; set; }
}

internal sealed partial class SouthService
{
    internal Task<int> Repair(HistoryRequest input) => Change(async s =>
    {
        var job = s.Visit(input.Reference);
        if (job.Change?.Outcome == "Checking") throw new RolloutConflict("Look up the original operation first.");
        var end = job.RepairThrough ?? job.Observed;
        if (end == null || end.Revision <= job.Current.Revision || job.Conflicts.Count != 0 || job.Quarantined != null)
            throw new RolloutConflict("Check the partner revision and resolve conflicts first.");
        job.RepairThrough = end;
        using var fetch = BookingTelemetry.Source.StartActivity("south.history.page");
        fetch?.SetTag("south.visit",job.Reference);
        fetch?.SetTag("south.through",end.Revision);
        var start = job.Current.Revision;
        var after = input.Overlap ? start - 1 : start;
        var read = $"field/{job.JobId}/history?after={after}&until={end.Revision}&take=2";
        FieldEvent[] page;
        try { page = await partner.Field<FieldEvent[]>(read); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
        {
            job.Issue = "Unknown. Retry history when the dispatcher responds.";
            return 0;
        }
        if (input.Omit) page = page.Skip(1).ToArray();
        foreach (var e in page)
        {
            if (e.Revision > end.Revision || e.Revision > job.Current.Revision + 1) break;
            job.Receive(e,s,"Partner history");
        }
        if (job.Quarantined != null || job.Conflicts.Count != 0) return 0;
        if (job.Current == end && job.Issue == null)
        {
            job.RepairThrough = null;
            job.RecoveredHistory = true;
            job.LastCheck = "Recovered";
            job.VerifiedAt = s.Seconds;
        }
        else job.Issue = "Incomplete history through r" + end.Revision + ". Continue recovery.";
        return job.Current.Revision - start;
    });
}

using Npgsql;

internal sealed record Sweep(int Seconds, string Fault, bool Force = false);
internal sealed record FieldSnapshot(string Result, FieldEvent? Event);

internal static partial class TechnicianLog
{
    private static async Task<IResult> Snapshot(long id, NpgsqlDataSource source, string drill = "Healthy")
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var e = await Latest(db,tx,id);
        if (drill == "Offline" || await BookingStore.ScalarAsync(db,tx,default,"SELECT fault FROM partner_fixture") is "Offline")
            return Results.StatusCode(503);
        if (drill == "Absent" || e == null) return Results.Ok(new FieldSnapshot("Absent",null));
        if (drill == "Stale") e = e with { Revision = 0 };
        if (drill == "Contradictory") e = e with { Depot = "North" };
        return Results.Ok(new FieldSnapshot("Available",e));
    }
}

internal sealed partial class FieldVisit
{
    public int Target { get; set; }
    public FieldEvent? Observed { get; set; }
    public string? LastCheck { get; set; }

    internal bool Compare(FieldSnapshot read, long seconds)
    {
        var remote = read.Event;
        // A delayed earlier revision must never unlock a buffered event that the dispatcher contradicts.
        if (remote != null && remote.JobId == JobId && remote.Reference == Reference && remote.Depot == "South" &&
            remote.Revision >= Math.Max(Current.Revision,Target) &&
            (Inbox.Any(item => (item.Id == remote.Id || item.Revision == remote.Revision) && item != remote) ||
             (Observed?.Revision == remote.Revision && Observed != remote)))
        {
            if (!Conflicts.Contains(remote)) Conflicts.Add(remote);
            LastCheck = "Contradictory";
            Issue = "Conflict with the dispatcher record. Keep the assignment and investigate.";
            return false;
        }
        LastCheck = remote switch
        {
            null => read.Result,
            _ when remote.JobId != JobId || remote.Reference != Reference || remote.Depot != "South" => "Contradictory",
            _ when remote.Revision < Math.Max(Current.Revision,Target) => "Stale",
            _ when remote.Revision == Current.Revision && remote != Current => "Contradictory",
            _ when remote.Revision > Current.Revision => "Missing update",
            _ => "Current"
        };
        if (LastCheck is "Current" or "Missing update")
        {
            VerifiedAt = seconds;
            Observed = remote;
            Target = remote!.Revision;
            if (LastCheck == "Current" && Conflicts.Count == 0 && Quarantined == null && Inbox.All(e => e.Revision <= Current.Revision))
                Issue = null;
        }
        if (LastCheck != "Current") Issue = LastCheck + ". Keep the current technician and verify history.";
        return LastCheck is "Current" or "Missing update";
    }
}

internal sealed partial class SouthService
{
    private async Task<FieldSnapshot> Snapshot(long id, string fault = "Healthy")
    {
        try { return await partner.Field<FieldSnapshot>($"field/{id}?drill={fault}"); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return new("Unknown",null);
        }
    }

    internal Task<int> Check(Sweep sweep)
    {
        if (sweep.Seconds is < 0 or > 3600 || sweep.Fault is not ("Healthy" or "Offline" or "Absent" or "Stale" or "Contradictory"))
            throw new RolloutConflict("Select a simulated check.");
        return Change(async s =>
        {
            var checkedJobs = 0;
            var healthy = true;
            foreach (var job in s.Jobs.Where(j => j.Status != "Completed" && (sweep.Force || s.Seconds - j.VerifiedAt >= 600)))
            {
                healthy &= job.Compare(await Snapshot(job.JobId, sweep.Fault),s.Seconds);
                job.Log(s.Seconds,"Partner check · " + job.LastCheck);
                checkedJobs++;
            }
            if (checkedJobs > 0)
            {
                s.Failures = healthy ? 0 : s.Failures + 1;
                s.ProbePassed = healthy && sweep.Force && s.Jobs.All(j => j.Issue == null);
                if (s.Mode == "Pilot" && s.Failures >= 3)
                    s.Control("Suspended","Three failed South field checks","Monitor");
            }
            return checkedJobs;
        },sweep.Seconds);
    }
}

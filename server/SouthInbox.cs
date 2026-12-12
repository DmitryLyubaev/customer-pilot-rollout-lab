internal sealed record Movement(string Reference, string Code, bool Notify);

internal sealed partial class FieldVisit
{
    public Guid? Quarantined { get; set; }
    public List<FieldEvent> Inbox { get; set; } = [];
    public List<FieldEvent> Conflicts { get; set; } = [];
    public List<Guid> Applied { get; set; } = [];
    public bool CanReview => Issue == null && Status == "Assigned" && Conflicts.Count == 0 && Change == null;

    internal string Receive(FieldEvent e, SouthState state, string source)
    {
        if (e.Depot != "South" || JobId != e.JobId || Reference != e.Reference ||
            e.Id == Guid.Empty || e.Revision < 1 || string.IsNullOrWhiteSpace(e.Code) || e.Code.Length > 20 ||
            e.Technician is not ("Ari" or "Bea" or "Cam" or "Dee"))
            throw new RolloutConflict("Notification outside the South pilot.");
        var original = state.Jobs.SelectMany(j => j.Inbox).FirstOrDefault(item => item.Id == e.Id);
        if (original == e) return "Duplicate";
        if (original != null || Inbox.Any(item => item.Revision == e.Revision) ||
            (Observed?.Revision == e.Revision && Observed != e) ||
            (RepairThrough?.Revision == e.Revision && RepairThrough != e))
        {
            if (!Conflicts.Contains(e)) Conflicts.Add(e);
            Issue = "Conflict: event identity or revision reused. Investigate before reassigning.";
            return "Conflict";
        }
        Inbox.Add(e);
        Log(state.Seconds,$"Received r{e.Revision} via {source}",received:e);
        if (Conflicts.Count > 0) return "Conflict";
        return Drain(state, source) > 0 ? "Applied" : "Buffered";
    }

    internal int Drain(SouthState state, string source)
    {
        if (Conflicts.Count != 0) return 0;
        var initial = Current.Revision;
        while (Current.Revision < (RepairThrough?.Revision ?? int.MaxValue) &&
            Inbox.SingleOrDefault(e => e.Revision == Current.Revision + 1) is { } next)
        {
            var status = state.Active!.Translate(next.Code);
            if (status == null || Quarantined == next.Id)
            {
                Quarantined = next.Id;
                Issue = $"Unmapped status at revision {next.Revision}. Review the original notification.";
                return Current.Revision - initial;
            }
            var reassigned = Change is { Outcome: "Applied" } && Change.Receipt?.Evidence == next;
            if (!reassigned && (next.Technician != Current.Technician ||
                (Status,status) is not (("Assigned","En route") or ("En route","On site") or ("On site","Completed"))))
            {
                Issue = "Contradictory field transition. Check partner history.";
                return Current.Revision - initial;
            }
            if ((next.Revision == RepairThrough?.Revision && next != RepairThrough) ||
                (next.Revision == Observed?.Revision && next != Observed))
            {
                Issue = "Contradictory history. Check the expected event.";
                return Current.Revision - initial;
            }
            Status = status;
            Current = next;
            Source = source;
            Applied.Add(next.Id);
            Log(state.Seconds,Status + " via " + Source);
            // A notification or a reviewed replay can finish the same page as a history read.
            if (Current == RepairThrough)
            {
                RepairThrough = null;
                RecoveredHistory = true;
                LastCheck = "Recovered";
            }
        }
        Issue = Inbox.Any(e => e.Revision > Current.Revision)
            ? $"Gap at revision {Current.Revision + 1}. Do not reassign."
            : Target > Current.Revision ? "Missing update. Check the remaining partner history." : null;
        return Current.Revision - initial;
    }
}

internal sealed partial class SouthService
{
    internal Task<int> Replay(string reference) => Change(s =>
    {
        var job = s.Visit(reference);
        if (job.Quarantined == null) return Task.FromResult(0);
        var e = job.Inbox.Single(item => item.Id == job.Quarantined);
        if (job.Conflicts.Count != 0 || s.Active?.Translate(e.Code) == null ||
            s.Candidate?.Id != s.Active.Id || s.Signoffs.LastOrDefault()?.Review.MapId != s.Active.Id)
            throw new RolloutConflict("Preview, approve and enable the corrected mapping first.");
        job.Quarantined = null;
        return Task.FromResult(job.Drain(s,"Reviewed replay"));
    });

    internal Task<string> Notify(FieldEvent e) => Change(s =>
    {
        var job = s.Visit(e.Reference);
        using var span = BookingTelemetry.Source.StartActivity("south.notification.receive");
        span?.SetTag("south.visit",job.Reference);
        span?.SetTag("south.event",e.Id.ToString());
        var result = job.Receive(e,s,"Notification");
        if (job.Issue?.StartsWith("Gap") == true)
        {
            using var gap = BookingTelemetry.Source.StartActivity("south.notification.gap");
            gap?.SetTag("south.expected_revision",job.Current.Revision+1);
        }
        return Task.FromResult(result);
    });

    internal async Task<FieldEvent> Move(Movement input)
    {
        var job = (await Read()).Visit(input.Reference);
        var e = await partner.Field<FieldEvent>($"field/{job.JobId}",new Progress(input.Code));
        if (input.Notify) await Notify(e);
        return e;
    }
}

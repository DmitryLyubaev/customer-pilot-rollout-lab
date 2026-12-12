internal sealed record Movement(string Reference, string Code, bool Notify);

internal sealed partial class FieldVisit
{
    public List<FieldEvent> Inbox { get; set; } = [];
    public List<FieldEvent> Conflicts { get; set; } = [];
    public List<Guid> Applied { get; set; } = [];

    internal string Receive(FieldEvent e, SouthState state, string source)
    {
        if (e.Depot != "South" || JobId != e.JobId || Reference != e.Reference ||
            e.Id == Guid.Empty || e.Revision < 1 || string.IsNullOrWhiteSpace(e.Code) || e.Code.Length > 20 ||
            e.Technician is not ("Ari" or "Bea" or "Cam" or "Dee"))
            throw new RolloutConflict("Notification outside the South pilot.");
        var original = state.Jobs.SelectMany(j => j.Inbox).FirstOrDefault(item => item.Id == e.Id);
        if (original == e) return "Duplicate";
        if (original != null || Inbox.Any(item => item.Revision == e.Revision))
        {
            if (!Conflicts.Contains(e)) Conflicts.Add(e);
            Issue = "Conflict: event identity or revision reused. Investigate before reassigning.";
            return "Conflict";
        }
        Inbox.Add(e);
        if (Conflicts.Count > 0) return "Conflict";
        return ApplyNext(state, source);
    }

    internal string ApplyNext(SouthState state, string source)
    {
        var next = Inbox.SingleOrDefault(e => e.Revision == Current.Revision + 1);
        if (next == null) return "Buffered";
        Status = state.Active!.Translate(next.Code) ?? throw new RolloutConflict("Review the notification code.");
        Current = next;
        Source = source;
        Applied.Add(next.Id);
        return "Applied";
    }
}

internal sealed partial class SouthService
{
    internal Task<string> Notify(FieldEvent e) => Change(s =>
        Task.FromResult(s.Visit(e.Reference).Receive(e,s,"Notification")));

    internal async Task<FieldEvent> Move(Movement input)
    {
        var job = (await Read()).Visit(input.Reference);
        var e = await partner.Field<FieldEvent>($"field/{job.JobId}",new Progress(input.Code));
        if (input.Notify) await Notify(e);
        return e;
    }
}

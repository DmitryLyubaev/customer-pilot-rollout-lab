internal sealed record EvidenceLine(long At, string Summary, int Revision, Guid EventId,
    string? TraceId = null, Guid? Operation = null);
internal sealed record CaseAction(string Reference, Guid CaseId, string? Note = null);

internal sealed record CaseState(string Status, int Revision, string Technician);
internal sealed record CaseSnapshot(Guid Mapping, string Name, string Contract, CaseState Portal,
    CaseState? Partner, Guid? Operation, string? Outcome);

internal sealed class FieldCase
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Opened { get; set; }
    public int Start { get; set; }
    public int? End { get; set; }
    public CaseSnapshot? Snapshot { get; set; }
    public long? Closed { get; set; }
    public string? Owner { get; set; }
    public string Impact { get; set; } = "Risk of sending a second technician";
    public string Next { get; set; } = "Compare the dispatcher's history before changing the assignment.";
    public List<string> Notes { get; set; } = [];
}

internal sealed partial class FieldVisit
{
    public List<FieldCase> Cases { get; set; } = [];
    public FieldCase? OpenCase => Cases.LastOrDefault(c => c.Closed == null);
    public List<EvidenceLine> Timeline { get; set; } = [];

    internal void Log(long at, string summary, Guid? operation = null, string? trace = null, FieldEvent? received = null)
    {
        var fact = received ?? Current;
        Timeline.Add(new(at,summary,fact.Revision,fact.Id,
            trace ?? System.Diagnostics.Activity.Current?.TraceId.ToString(),operation));
    }

    internal void Observe(SouthState state, int offset)
    {
        var at = state.Seconds;
        if (Change?.Outcome == "Checking") Issue ??= "Unknown assignment outcome. Look up the operation.";
        if (Issue != null && OpenCase == null)
        {
            Cases.Add(new FieldCase { Opened = at, Start = offset });
            Log(at,Issue);
        }
        if (OpenCase is not { } incident) return;
        var map = state.Active!;
        var related = Change != null && Timeline.Skip(incident.Start).Any(line => line.Operation == Change.Order.Id);
        var unavailable = Change?.Outcome == "Checking" || LastCheck is "Unknown" or "Absent" or "Stale" or "Contradictory";
        var latest = unavailable ? null : new[] { Observed,Change?.Receipt?.Evidence }.OfType<FieldEvent>()
            .Where(e => e.Revision >= Current.Revision).OrderByDescending(e => e.Revision).FirstOrDefault();
        incident.Snapshot = new(map.Id,map.Name,map.Contract,new(Status,Current.Revision,Current.Technician),
            latest == null ? null : new(map.Translate(latest.Code) ?? "Unknown",latest.Revision,latest.Technician),
            related ? Change?.Order.Id : null,related ? Change?.Outcome : null);
        if (Issue != null) incident.Next = Issue;
        else
        {
            incident.Closed = at;
            Log(at,"Reconciled with dispatch");
            incident.End = Timeline.Count;
        }
    }
}

internal sealed partial class SouthService
{
    private static FieldCase ActiveCase(FieldVisit job, CaseAction input, string actor)
    {
        if (actor is not ("Sam" or "Lee") || job.OpenCase is not { } active || active.Id != input.CaseId)
            throw new RolloutConflict("Select a current case and support operator.");
        return active;
    }

    internal Task<bool> Claim(CaseAction input, string actor) => Change(s =>
    {
        var job = s.Visit(input.Reference);
        var incident = ActiveCase(job,input,actor);
        if (incident.Owner != null) throw new RolloutConflict("Already owned by " + incident.Owner);
        incident.Owner = actor;
        job.Log(s.Seconds,"Claimed by " + actor);
        return Task.FromResult(true);
    });

    internal Task<bool> Note(CaseAction input, string actor) => Change(s =>
    {
        var job = s.Visit(input.Reference);
        var incident = ActiveCase(job,input,actor);
        if (actor != incident.Owner || string.IsNullOrWhiteSpace(input.Note) || input.Note.Length > 180)
            throw new RolloutConflict("Only the owner can add a short handover note.");
        incident.Notes.Add(input.Note.Trim());
        job.Log(s.Seconds,"Handover recorded by " + actor);
        return Task.FromResult(true);
    });
}

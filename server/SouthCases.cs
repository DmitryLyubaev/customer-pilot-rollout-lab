internal sealed record EvidenceLine(long At, string Summary, int Revision, Guid EventId,
    string? TraceId = null, Guid? Operation = null);
internal sealed record CaseAction(string Reference, Guid CaseId, string? Note = null);

internal sealed class FieldCase
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Opened { get; set; }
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

    internal void Log(long at, string summary, Guid? operation = null, string? trace = null)
    {
        Timeline.Add(new(at,summary,Current.Revision,Current.Id,
            trace ?? System.Diagnostics.Activity.Current?.TraceId.ToString(),operation));
    }

    internal void Observe(long at)
    {
        if (Issue != null && OpenCase == null)
        {
            Cases.Add(new FieldCase { Opened = at });
            Log(at,Issue);
        }
        else if (Issue == null && OpenCase is { } active)
        {
            active.Closed = at;
            Log(at,"Reconciled with dispatch");
        }
        if (OpenCase is { } pending) pending.Next = Issue!;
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

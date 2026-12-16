using System.Security.Cryptography;
using System.Text.Json;

internal sealed record ReadinessIssue(string Code, string? Source, string Owner, string Correction, bool Blocking);
internal sealed record ReadinessResult(Guid Id, string Candidate, int InputRevision, int MappingRevision, int PolicyRevision,
    DateTimeOffset At, ReadinessIssue[] Issues)
{
    public bool Ready => !Issues.Any(issue => issue.Blocking);
}
internal sealed record SourceCorrection(int Revision, string Source, string Correction);

internal sealed partial class EnterpriseState
{
    public int SourceRevision { get; set; } = 1;
    public ReadinessResult? Readiness { get; set; }
    public bool ReadinessCurrent => Readiness?.Candidate == EnterpriseStore.Candidate(this);
}

internal sealed partial class EnterpriseStore
{
    internal static string Candidate(EnterpriseState state) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new { state.SourceRevision, state.Source, Mapping = state.Mapping.Revision, Policy = state.Policy.Revision, state.Discovery.Decisions })));

    internal Task<ReadinessResult> Assess(string unit) => Change(unit, (workspace, state) =>
    {
        var preview = Map(state);
        var issues = new List<ReadinessIssue>();
        foreach (var decision in state.Discovery.Decisions.Where(d => d.Critical && d.Resolution is null))
            issues.Add(new("discovery", null, state.Discovery.Owner, decision.Question, true));
        foreach (var hold in preview.Holds)
            issues.Add(new(hold.Code, hold.Source, state.Discovery.Owner, hold.Reason, true));
        foreach (var hold in LoadMappedRows(workspace, preview.Rows, true).Held)
            issues.Add(new("import_conflict", hold.Source, state.Discovery.Owner, hold.Reason, true));
        foreach (var row in preview.Rows.Where(r => !r.FeePresent))
            issues.Add(new("dependency", row.Source, row.Owner, "Attach and review the required fee schedule.", true));
        if (preview.Repeated > 0)
            issues.Add(new("repeat", null, state.Discovery.Owner, $"{preview.Repeated} exact source repeat held out of the import.", false));
        return state.Readiness = new(Guid.NewGuid(), Candidate(state), state.SourceRevision, state.Mapping.Revision,
            state.Policy.Revision, workspace.Now, issues.ToArray());
    });

    internal Task<int> CorrectSource(string unit, SourceCorrection input) => Change(unit, (_, state) =>
    {
        if (input.Revision != state.SourceRevision)
            throw new EngagementError("stale_source", "Refresh and check the current source revision.");
        if (input.Correction == "new-work")
        {
            if (input.Source != "KS-054") throw new EngagementError("source_missing", "Use KS-054 for the new-work fixture.", 400);
            if (state.Source.Any(row => row.Source == input.Source)) return state.SourceRevision;
            state.Source.Add(new("KR-054", "ALT-054", "KS-054", "TEAM", "2027-01-12", "30.00", "30.00", "OPEN", true));
            return ++state.SourceRevision;
        }
        var index = state.Source.FindIndex(row => row.Source == input.Source);
        if (index < 0) throw new EngagementError("source_missing", "The selected source row is absent.", 404);
        var row = state.Source[index];
        var corrected = input.Correction switch
        {
            "assign-owner" => row with { OwnerCode = "TEAM" },
            "attach-fee" => row with { FeePresent = true },
            "update-amount" => row with { Gross = "30.00", Forecast = "30.00" },
            _ => throw new EngagementError("unknown_correction", "Choose a supported fixture correction.", 400)
        };
        if (row == corrected) return state.SourceRevision;
        for (var i = 0; i < state.Source.Count; i++)
            if (state.Source[i] == row) state.Source[i] = corrected;
        return ++state.SourceRevision;
    });
}

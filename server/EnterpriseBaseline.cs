internal sealed record LegacyObservation(string Source, string[] Touches, int Rework, bool CorrectHandoff, bool Blocked);
internal sealed record AdoptionCounts(int Eligible, int ManualTouches, int Rework, int CorrectHandoffs, int Blocked);
internal sealed record LegacyBaseline(string Unit, string Seed, Guid LegacyEvidence, string Candidate, DateTimeOffset Start,
    DateTimeOffset End, string[] Cohort, string[] SuccessCriteria, LegacyObservation[] Observations, AdoptionCounts Counts);

internal sealed partial class EnterpriseState
{
    public LegacyBaseline? Baseline { get; set; }
}

internal sealed partial class EnterpriseStore
{
    internal async Task<object> Adoption(string unit, string actor)
    {
        var workspace = await engagements.Read(unit);
        var state = Scope(unit, workspace.Enterprise);
        var observed = MeasureAdoption(unit, workspace, state);
        return new { unit, baseline = state.Baseline, observed.Events, observed.Workflows,
            friction = Friction(workspace, state, observed.Events),
            expansion = Expansion(unit, workspace, state, observed),
            guidance = Guides(workspace,state).Where(item => !state.GuidanceDismissals.Contains(Dismissal(actor,item.Id))).ToArray() };
    }

    internal Task<LegacyBaseline> FreezeBaseline(string unit) => Change(unit, (_, state) =>
    {
        if (state.Baseline is { } prior) return prior;
        var capture = state.LegacyCapture ??
            throw new EngagementError("baseline_missing", "Capture the legacy comparison before measuring the candidate.");
        string[] cohort = ["KS-042", "KS-043", "KS-044"];
        if (cohort.Any(source => capture.Rows.All(row => row.Source != source)))
            throw new EngagementError("cohort_missing", "The source capture is missing a required cohort case.");
        LegacyObservation[] observations =
        [
            new(cohort[0], ["Read sheet","Cross-check evidence","Forward pack","Check recipient"], 0, true, false),
            new(cohort[1], ["Read sheet","Re-enter evidence","Correct entry","Forward pack"], 1, true, false),
            new(cohort[2], ["Read sheet","Request schedule","Place hold"], 0, false, true)
        ];
        return state.Baseline = new(unit, "kestrel-cohort-1", capture.Id, capture.Candidate, capture.At,
            capture.At.AddDays(1), cohort, state.Discovery.SuccessMeasures.ToArray(), observations,
            new(cohort.Length, observations.Sum(item => item.Touches.Length), observations.Sum(item => item.Rework),
                observations.Count(item => item.CorrectHandoff), observations.Count(item => item.Blocked)));
    });
}

internal sealed record UsageAction(Guid Id, string Reference, string Kind, string Reason);
internal sealed record UsageObservation(Guid Id, string Reference, string Kind, string Reason, string Actor, DateTimeOffset At);
internal sealed record CaseFriction(string Reference, string State, bool Resumed, int Exports, int Manual, string? Hypothesis);

internal sealed partial class EnterpriseState
{
    public List<UsageObservation> UsageObservations { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    private const int StallMinutes = 45;

    internal Task<UsageObservation> RecordUsage(string unit, string actor, UsageAction input) =>
        Change(unit, (workspace, state) =>
        {
            if (input.Kind is not ("export" or "manual") || input.Id == Guid.Empty)
                throw new EngagementError("invalid_usage", "Use a unique action ID and select export or manual.", 400);
            var row = EngagementStore.Case(workspace, input.Reference);
            if (state.Baseline?.Cohort.Contains(row.Source) != true)
                throw new EngagementError("cohort_missing", "Choose an imported case in the frozen cohort.");
            var reason = RequiredText(input.Reason);
            var original = state.UsageObservations.SingleOrDefault(item => item.Id == input.Id);
            if (original is not null)
                return original.Reference == input.Reference && original.Kind == input.Kind &&
                    original.Actor == actor && original.Reason == reason ? original :
                    throw new EngagementError("usage_conflict", "This action ID belongs to a different observation.");
            var result = new UsageObservation(input.Id, row.Id, input.Kind, reason, actor, workspace.Now);
            state.UsageObservations.Add(result);
            return result;
        });

    private static CaseFriction[] Friction(EngagementWorkspace workspace, EnterpriseState state, AdoptionEvent[] events, bool includePause = true)
    {
        var baseline = state.Baseline;
        if (baseline is null) return [];
        return workspace.Cases.Where(row => baseline.Cohort.Contains(row.Source)).OrderBy(row => row.Id).Select(row =>
        {
            var times = events.Where(item => item.Source == row.Source).Select(item => item.At).Distinct().Order().ToArray();
            var end = workspace.Now < baseline.End ? workspace.Now : baseline.End;
            var recent = times.LastOrDefault(baseline.Start);
            var intentional = includePause && workspace.Paused || row.PendingReceiptOperation.HasValue ||
                row.Tasks.Any(task => EngagementStore.References(row, task) is null);
            var complete = row.SignOffs.Any(signoff => signoff.Revision == row.Revision);
            var label = intentional ? "Intentional hold" : complete ? "Review complete" :
                Age(end, recent) >= StallMinutes ? "Stalled" : "In progress";
            var resumed = times.Zip(times.Skip(1)).Any(pair => Age(pair.Second,pair.First) >= StallMinutes);
            var reports = state.UsageObservations.Where(item => item.Reference == row.Id && item.At >= baseline.Start && item.At < baseline.End).ToArray();
            var exports = reports.Count(item => item.Kind == "export");
            return new CaseFriction(row.Id, label, resumed, exports, reports.Count(item => item.Kind == "manual"),
                exports > 1 ? "Hypothesis: repeated export may indicate an offline workaround." : null);
        }).ToArray();
    }
}

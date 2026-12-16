using System.Globalization;

internal sealed record ShadowDifference(string Source, string Kind, long? LegacyCents, long? CandidateCents,
    string LegacyDecision, string CandidateDecision);
internal sealed record ParallelComparison(Guid Id, string Candidate, DateTimeOffset At, long LegacyCents,
    long CandidateCents, ShadowDifference[] Rows)
{
    public bool Reconciled => Rows.All(row => row.Kind is "match" or "duplicate");
}

internal sealed partial class EnterpriseState
{
    public ParallelComparison? Comparison { get; set; }
    public ParallelComparison? LegacyCapture { get; set; }
    public bool ComparisonCurrent => Comparison?.Candidate == EnterpriseStore.Candidate(this);
}

internal sealed partial class EnterpriseStore
{
    internal Task<ParallelComparison> Compare(string unit) => Change(unit, (workspace, state) =>
    {
        var result = CompareFrozen(state, workspace.Now);
        state.LegacyCapture ??= result;
        return state.Comparison = result;
    });

    internal static ParallelComparison CompareFrozen(EnterpriseState state, DateTimeOffset now)
    {
        var mapped = Map(state).Rows.ToDictionary(row => row.Source);
        var differences = new List<ShadowDifference>();
        long legacyTotal = 0;
        long candidateTotal = 0;
        foreach (var group in state.Source.GroupBy(row => row.Source))
        {
            var original = group.First();
            var legacyCents = decimal.TryParse(original.Gross, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
                ? (long)(amount * 100) : (long?)null;
            var legacyOutcome = original.Status == "OK" ? "Allow" : "Hold";
            if (mapped.TryGetValue(original.Source, out var row))
            {
                var candidateOutcome = row.Status == "approved" && row.FeePresent ? "Allow" : "Hold";
                var kind = legacyCents != row.Cents ? "amount" : legacyOutcome != candidateOutcome ? "decision" : "match";
                differences.Add(new(original.Source, kind, legacyCents, row.Cents, legacyOutcome, candidateOutcome));
                legacyTotal += legacyCents ?? 0;
                candidateTotal += row.Cents;
            }
            else differences.Add(new(original.Source, "missing", legacyCents, null, legacyOutcome, "Absent"));
            if (group.Count() > 1)
                differences.Add(new(original.Source, "duplicate", legacyCents, null, "Repeated", "Excluded"));
        }
        return new(Guid.NewGuid(), Candidate(state), now, legacyTotal, candidateTotal, differences.ToArray());
    }
}

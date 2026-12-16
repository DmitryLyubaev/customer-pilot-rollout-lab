internal sealed record HealthCase(string Reference, int Revision, int? PendingMinutes, bool Unresolved);
internal sealed record UnitHealth(string Unit, DateTimeOffset At, int Backlog, int? OldestMinutes,
    int Unresolved, int Verified, int Attempted, double? SuccessRate, int? FreshnessMinutes, HealthCase[] Cases);

internal sealed partial class EnterpriseState
{
    public Dictionary<string, DateTimeOffset> IntakeTimes { get; init; } = new();
    public Dictionary<Guid, DateTimeOffset> ReceiptVerifications { get; init; } = new();
    public HashSet<Guid> DelayedResponses { get; init; } = [];

    internal bool ReceiptPending(Guid operation) =>
        (LostReplies.Contains(operation) || DelayedResponses.Contains(operation)) && !ReceiptVerifications.ContainsKey(operation);
}

internal sealed partial class EnterpriseStore
{
    internal async Task<UnitHealth> MetricsHealth(string unit)
    {
        var workspace = await engagements.Read(unit);
        return DescribeHealth(unit, workspace, Scope(unit, workspace.Enterprise));
    }

    private static UnitHealth DescribeHealth(string unit, EngagementWorkspace workspace, EnterpriseState state)
    {
        var receipts = workspace.Cases.SelectMany(row => row.Receipts).ToArray();
        var open = receipts.Where(receipt => state.ReceiptPending(receipt.Operation)).ToArray();
        var cases = workspace.Cases.Select(row =>
        {
            var pending = row.Receipts.All(receipt => receipt.Revision != row.Revision);
            return new HealthCase(row.Id, row.Revision,
                pending ? Age(workspace.Now, state.IntakeTimes.GetValueOrDefault(row.Source, row.Due)) : null,
                open.Any(receipt => row.Receipts.Contains(receipt)));
        }).OrderBy(row => row.Reference, StringComparer.Ordinal).ToArray();
        var last = state.IntakeTimes.Values.Concat(receipts.Select(receipt => receipt.At))
            .Concat(state.ReceiptVerifications.Values).Select(value => (DateTimeOffset?)value).Max();
        var verified = receipts.Length - open.Length;
        return new(unit, workspace.Now, cases.Count(row => row.PendingMinutes.HasValue),
            cases.Max(row => row.PendingMinutes), open.Length, verified, receipts.Length,
            receipts.Length == 0 ? null : (double)verified / receipts.Length,
            last is { } sample ? Age(workspace.Now, sample) : null, cases);
    }

    private static int Age(DateTimeOffset now, DateTimeOffset prior) => Math.Max(0, (int)(now - prior).TotalMinutes);
}

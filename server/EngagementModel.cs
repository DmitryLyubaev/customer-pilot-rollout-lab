internal sealed record EngagementTask
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public string State { get; set; } = "Open";
    public int Version { get; set; } = 1;
}

internal sealed record EngagementCase
{
    public required string Id { get; init; }
    public required string Source { get; init; }
    public required string Owner { get; init; }
    public required DateTimeOffset Due { get; init; }
    public required string LegacyStatus { get; init; }
    public required List<EngagementTask> Tasks { get; init; }
}

internal sealed class EngagementWorkspace
{
    public List<EngagementCase> Cases { get; init; } = [];
}

internal sealed record ImportHold(int Row, string Source, string Reason);
internal sealed record ImportReconciliation(int Input, int Accepted, int Created, int Unchanged, ImportHold[] Held, bool DryRun);
internal sealed record ImportEngagements(string Csv, bool DryRun);

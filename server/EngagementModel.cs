internal sealed record EngagementTask
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public string State { get; set; } = "Open";
    public int Version { get; set; } = 1;
    public string[] Dependencies { get; set; } = [];
    public string? Assignee { get; set; }
    public string? SubmittedBy { get; set; }
    public EvidenceRef[] SubmittedEvidence { get; set; } = [];
    public Guid? Approval { get; set; }
}

internal sealed record EngagementCase
{
    public required string Id { get; init; }
    public required string Source { get; init; }
    public required string Owner { get; init; }
    public required DateTimeOffset Due { get; init; }
    public required string LegacyStatus { get; init; }
    public required List<EngagementTask> Tasks { get; init; }
    public List<ScheduleRevision> Documents { get; init; } = [];
    public int Revision { get; set; } = 1;
    public List<EngagementDecision> History { get; init; } = [];
    public List<EngagementSignOff> SignOffs { get; init; } = [];
    public List<EngagementReceipt> Receipts { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? PendingReceiptOperation { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public UnsentRelease? UnsentRelease { get; set; }
}

internal sealed class EngagementWorkspace
{
    public List<EngagementCase> Cases { get; init; } = [];
    public DateTimeOffset Now { get; set; } = new(2027,1,12,9,0,0,TimeSpan.Zero);
    public bool Activated { get; set; }
    public bool Paused { get; set; }
    public ReviewUat? Uat { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EnterpriseState? Enterprise { get; set; }
}

internal sealed record EngagementDecision(Guid Id,string Action,string? Task,string Actor,DateTimeOffset At,
    string Reason,EvidenceRef[] Evidence);
internal sealed record EngagementSignOff(Guid Id,int Revision,string Digest,string Actor,DateTimeOffset At,
    string Reason,Guid[] Approvals,EvidenceRef[] Evidence);

internal sealed record ImportHold(int Row, string Source, string Reason);
internal sealed record ImportReconciliation(int Input, int Accepted, int Created, int Unchanged, ImportHold[] Held, bool DryRun);
internal sealed record ImportEngagements(string Csv, bool DryRun);

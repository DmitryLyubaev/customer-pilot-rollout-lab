using System.Security.Cryptography;
using System.Text.Json;

internal sealed record ScopedReviewEvidence(string Unit, string Reference, string Stamp, string Source,
    int Revision, string Mode, Guid? Checkpoint, string[] MissingDependencies, bool StaleSignOff,
    EvidenceRef[] Documents, EngagementSignOff[] Approvals, EngagementDecision[] Timeline,
    EngagementReceipt[] Receipts, Guid[] LostReplies, string[] Unknowns);
internal sealed partial class EnterpriseState
{
    public HashSet<Guid> LostReplies { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    internal async Task<ScopedReviewEvidence> Evidence(string unit, string id) =>
        ReadEvidence(unit, id, await engagements.Read(unit));

    internal static ScopedReviewEvidence ReadEvidence(string unit, string id, EngagementWorkspace workspace)
    {
        var row = EngagementStore.Case(workspace, id);
        var state = Scope(unit, workspace.Enterprise);
        var documents = row.Documents.Select(doc => new EvidenceRef(doc.Schedule, doc.Revision, doc.Digest)).ToArray();
        var missing = row.Tasks.SelectMany(task => task.Dependencies).Distinct()
            .Where(schedule => EngagementStore.Latest(row, schedule) is null).Order().ToArray();
        var unknowns = row.Tasks.Where(task => task.Dependencies.Length == 0)
            .Select(task => "Missing dependency definition for " + task.Id).ToArray();
        var stamp = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            unit, id, row.Revision, documents, Tasks = row.Tasks.Select(task => new {task.Id, task.Version, task.State}),
            SignOffs = row.SignOffs.Select(signoff => signoff.Id), Receipts = row.Receipts.Select(receipt => receipt.Id),
            Source = state.Source.FirstOrDefault(source => source.Source == row.Source), state.Mode, state.Checkpoint,
        })));
        return new(unit, id, stamp, row.Source, row.Revision, state.Mode, state.Checkpoint?.Id, missing,
            row.SignOffs.Count > 0 && row.SignOffs.All(signoff => signoff.Revision != row.Revision),
            documents, row.SignOffs.ToArray(), row.History.ToArray(), row.Receipts.ToArray(),
            row.Receipts.Where(receipt => state.LostReplies.Contains(receipt.Operation)).Select(receipt => receipt.Operation).ToArray(), unknowns);
    }
}

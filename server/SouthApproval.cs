internal sealed record FieldAcceptance(Guid MapId, string Depot, string Reason);
internal sealed record FieldActivation(Guid MapId);
internal sealed record FieldSignoff(FieldAcceptance Review, long DecisionId, string DispatchEvidence, DateTimeOffset At);

internal sealed partial class SouthState
{
    public List<FieldSignoff> Signoffs { get; set; } = [];
    public FieldMap? Active { get; set; }
}

internal sealed partial class SouthService
{
    private async Task<FieldMap> RequireMap(SouthState s, Guid id)
    {
        if (s.Candidate is not { Passed: true, Depot: "South" } candidate || candidate.Id != id ||
            candidate.Contract != (await partner.Field<FieldContract>("field/contract")).Id ||
            !(await dispatch.GateAsync(partner)).Eligible)
            throw new RolloutConflict("Recheck North and the current South field examples.");
        return candidate;
    }

    internal Task<FieldSignoff> Accept(FieldAcceptance input) => Change(async s =>
    {
        if (input.Depot != "South" || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 160)
            throw new RolloutConflict("Record the South supervisor's reason.");
        await RequireMap(s, input.MapId);
        var shadow = await dispatch.Preview();
        if (!shadow.Passed) throw new RolloutConflict("Repeat dispatch acceptance.");
        var decision = (await dispatch.Pilot()).Active.Contains("South")
            ? s.Signoffs.LastOrDefault()?.DecisionId ?? throw new RolloutConflict("Use a fresh South rehearsal.")
            : (await dispatch.Decide(new("South",shadow.Evidence,true,input.Reason), partner)).Id;
        var record = new FieldSignoff(input,decision,shadow.Evidence,DateTimeOffset.UtcNow);
        s.Signoffs.Add(record);
        return record;
    });

    internal Task<bool> Enable(Guid id) => Change(async s =>
    {
        var candidate = await RequireMap(s,id);
        var last = s.Signoffs.LastOrDefault();
        if (last == null || last.Review.MapId != id || last.DispatchEvidence != (await dispatch.Preview()).Evidence)
            throw new RolloutConflict("Obtain fresh South approval.");
        if (!(await dispatch.Pilot()).Active.Contains("South"))
            await dispatch.Activate(new("South", last.DecisionId),partner);
        s.Active = candidate;
        return true;
    });
}

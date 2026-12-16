internal sealed record CutoverRequest(string Action, Guid? Checkpoint = null);
internal sealed record UnitCheckpoint(Guid Id, string Candidate, int SourceRevision, string Status, DateTimeOffset At,
    string Actor, int Created = 0);

internal sealed partial class EnterpriseState
{
    public bool PendingReconciliation { get; set; }
    public UnitCheckpoint? Checkpoint { get; set; }
    public List<UnitCheckpoint> CutoverHistory { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    internal Task<UnitCheckpoint> Cutover(string unit, string actor, CutoverRequest request) =>
        Change(unit, (workspace, state) =>
        {
            return request.Action switch
            {
                "begin" => Begin(unit, workspace, state, actor),
                "resume" => Resume(unit, workspace, state, actor, request.Checkpoint),
                "fallback" => Fallback(workspace, state, actor, request.Checkpoint),
                "reconcile" => Reconcile(unit, workspace, state, actor),
                _ => throw new EngagementError("unsupported_transition", "Choose begin, resume, fallback or reconcile.", 400)
            };
        });

    internal static void RequireReconciled(EnterpriseState state)
    {
        if (!state.ReadinessCurrent || state.Readiness?.Ready != true)
            throw new EngagementError("readiness_hold", "Complete readiness on the current source, mapping and policy.");
        if (!state.ComparisonCurrent || state.Comparison?.Reconciled != true)
            throw new EngagementError("comparison_hold", "Reconcile the current rows in parallel before cutover.");
    }

    private static UnitCheckpoint Begin(string unit, EngagementWorkspace workspace, EnterpriseState state, string actor)
    {
        var expansion = RequireExpansion(unit, workspace, state);
        if (!CanCutOver(unit,expansion)) throw new EngagementError("legacy_control", "This unit remains on legacy.");
        if (state.Mode != "Legacy" || state.PendingReconciliation)
            throw new EngagementError("transition_hold", "Finish the current checkpoint or reconcile the fallback delta.");
        RequireReconciled(state);
        RequireSupervisor(unit, state, expansion);
        workspace.Paused = true;
        state.Mode = "Frozen";
        return RecordCheckpoint(state, new(Guid.NewGuid(), Candidate(state), state.SourceRevision, "Frozen", workspace.Now, actor));
    }

    private static UnitCheckpoint Resume(string unit, EngagementWorkspace workspace, EnterpriseState state, string actor, Guid? id)
    {
        var checkpoint = MatchingCheckpoint(state, id);
        if (checkpoint.Status == "Applied" && state.Mode == "Pilot") return checkpoint;
        if (checkpoint.Status != "Frozen" || state.Mode != "Frozen")
            throw new EngagementError("transition_hold", "Begin a current cutover checkpoint first.");
        var expansion = RequireExpansion(unit, workspace, state);
        if (checkpoint.Candidate != Candidate(state))
            throw new EngagementError("stale_checkpoint", "The source or policy moved. Fall back and reconcile the delta.");
        RequireReconciled(state);
        RequireSupervisor(unit, state, expansion);
        var import = ApplyMapping(unit, workspace, state, actor);
        RequireImported(import);
        RequireExpansion(unit, workspace, state);
        workspace.Activated = true;
        workspace.Paused = false;
        state.Mode = "Pilot";
        return RecordCheckpoint(state, checkpoint with { Status = "Applied", At = workspace.Now, Actor = actor, Created = import.Created });
    }

    private static UnitCheckpoint Fallback(EngagementWorkspace workspace, EnterpriseState state, string actor, Guid? id)
    {
        var checkpoint = MatchingCheckpoint(state, id);
        if (checkpoint.Status is not ("Frozen" or "Applied"))
            throw new EngagementError("transition_hold", "There is no active checkpoint to fall back from.");
        workspace.Activated = false;
        workspace.Paused = true;
        state.Mode = "Legacy";
        state.PendingReconciliation = true;
        state.Acceptance = null;
        state.ExpansionAcceptance = null;
        return RecordCheckpoint(state, checkpoint with { Status = "Fallback", At = workspace.Now, Actor = actor });
    }

    private static UnitCheckpoint Reconcile(string unit, EngagementWorkspace workspace, EnterpriseState state, string actor)
    {
        if (!state.PendingReconciliation || state.Mode != "Legacy")
            throw new EngagementError("transition_hold", "Fall back before reconciling the pending source delta.");
        RequireReconciled(state);
        var delta = ApplyMapping(unit, workspace, state, actor);
        RequireImported(delta);
        state.PendingReconciliation = false;
        return RecordCheckpoint(state, new(Guid.NewGuid(), Candidate(state), state.SourceRevision,
            "Delta reconciled", workspace.Now, actor, delta.Created));
    }

    private static UnitCheckpoint MatchingCheckpoint(EnterpriseState state, Guid? id) =>
        state.Checkpoint is { } checkpoint && checkpoint.Id == id ? checkpoint :
            throw new EngagementError("stale_checkpoint", "Select the current unit checkpoint.");

    private static UnitCheckpoint RecordCheckpoint(EnterpriseState state, UnitCheckpoint checkpoint)
    {
        state.Checkpoint = checkpoint;
        state.CutoverHistory.Add(checkpoint);
        return checkpoint;
    }

    private static void RequireImported(ImportReconciliation result)
    {
        if (result.Held.Length > 0) throw new EngagementError("import_hold", "Resolve conflicting existing source identities.");
    }
}

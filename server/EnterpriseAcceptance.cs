internal sealed record SupervisorCheck(string Id, string Expected, string Actual, bool Passed);
internal sealed record EnterpriseAcceptance(Guid Id, string Unit, string Candidate, Guid? Readiness, Guid? Comparison,
    string Actor, DateTimeOffset At, SupervisorCheck[] Checks, Guid? Expansion = null)
{
    public bool Passed => Checks.All(check => check.Passed);
}
internal sealed record SupervisorApproval(Guid Acceptance, string Reason);
internal sealed record EnterpriseDecisionRecord(string Unit, string Outcome, string Candidate, Guid? Acceptance,
    string? Actor, DateTimeOffset? At, string Reason, SupervisorCheck[] Checks, ReadinessIssue[] Exceptions,
    Guid? Readiness, Guid? Comparison, EnterpriseRequirement[] Requirements);

internal sealed partial class EnterpriseState
{
    public EnterpriseAcceptance? Acceptance { get; set; }
    public List<EnterpriseDecisionRecord> SupervisoryHistory { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    internal Task<EnterpriseAcceptance> Accept(string unit, string actor) => Change(unit, (workspace, state) =>
    {
        var expansion = ExpansionAuthority(unit,workspace,state);
        return state.Acceptance = new(Guid.NewGuid(), unit, Candidate(state), state.Readiness?.Id, state.Comparison?.Id,
            actor, workspace.Now, Checks(unit,state,expansion), expansion);
    });

    internal Task<EnterpriseDecisionRecord> Supervise(string unit, string actor, SupervisorApproval input) =>
        Change(unit, (workspace, state) =>
        {
            var expansion = RequireExpansion(unit, workspace, state);
            RequireReconciled(state);
            var run = state.Acceptance;
            if (run is null || run.Id != input.Acceptance || !run.Passed || !AcceptanceCurrent(state, run, expansion))
                throw new EngagementError("stale_acceptance", "Run and review current supervisor acceptance first.");
            var decision = new EnterpriseDecisionRecord(unit, "GO", Candidate(state), run.Id, actor,
                workspace.Now, RequiredText(input.Reason), run.Checks, state.Readiness!.Issues,
                run.Readiness, run.Comparison, state.Discovery.Requirements);
            state.SupervisoryHistory.Add(decision);
            return decision;
        });

    internal static EnterpriseDecisionRecord Decision(string unit, EnterpriseState state, Guid? expansion)
    {
        var stamp = Candidate(state);
        var accepted = state.Acceptance;
        var signed = state.SupervisoryHistory.LastOrDefault();
        if (signed is not null && accepted is not null && signed.Acceptance == accepted.Id && AcceptanceCurrent(state, accepted, expansion))
            return signed;
        var checks = Checks(unit, state, expansion);
        return new(unit, "HOLD", stamp, accepted?.Id, null, null,
            checks.FirstOrDefault(check => !check.Passed)?.Expected ?? "Record fresh supervisor GO for the current candidate.",
            checks, state.Readiness?.Issues ?? [], state.Readiness?.Id, state.Comparison?.Id, state.Discovery.Requirements);
    }

    private static void RequireSupervisor(string unit, EnterpriseState state, Guid? expansion)
    {
        if (Decision(unit, state, expansion).Outcome != "GO")
            throw new EngagementError("supervisor_hold", "Record fresh supervisor GO for the current cutover candidate.");
    }

    private static bool AcceptanceCurrent(EnterpriseState state, EnterpriseAcceptance run, Guid? expansion) =>
        run.Candidate == Candidate(state) && run.Readiness == state.Readiness?.Id && run.Comparison == state.Comparison?.Id &&
        run.Expansion == expansion && (run.Unit != "ridge" || expansion.HasValue);

    private static bool CanCutOver(string unit, Guid? expansion) =>
        unit == "harbour" || unit == "ridge" && expansion.HasValue;

    private static SupervisorCheck[] Checks(string unit, EnterpriseState state, Guid? expansion) =>
    [
        Check("unit", "Pilot unit is in scope", CanCutOver(unit, expansion)),
        Check("requirements", "Resolve critical discovery decisions", state.Discovery.Decisions.All(d => !d.Critical || d.Resolution != null)),
        Check("readiness", "Pass readiness against the current candidate", state.ReadinessCurrent && state.Readiness?.Ready == true),
        Check("comparison", "Reconcile current parallel rows", state.ComparisonCurrent && state.Comparison?.Reconciled == true)
    ];

    private static SupervisorCheck Check(string id, string expected, bool passed) =>
        new(id, expected, passed ? "Passed" : "Hold", passed);
}

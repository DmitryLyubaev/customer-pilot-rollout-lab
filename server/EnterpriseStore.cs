internal sealed record EnterpriseRequirement(string Id, string Need, string Acceptance);
internal sealed record EnterpriseDecision(string Id, string Question, bool Critical, string? Resolution = null, string? Actor = null);
internal sealed record EnterpriseDiscovery(string Owner, int Volume, string Workflow, string ExceptionPolicy,
    string[] SuccessMeasures, EnterpriseRequirement[] Requirements, EnterpriseDecision[] Decisions);
internal sealed record DiscoveryResolution(string Decision, string Reason);

internal sealed partial class EnterpriseState
{
    public string Mode { get; set; } = "Legacy";
    public EnterpriseDiscovery Discovery { get; set; } = EnterpriseStore.NewDiscovery();
}

internal sealed partial class EnterpriseStore(EngagementStore engagements)
{
    internal static bool IsUnit(string id) => id is "harbour" or "ridge" or "plains";

    internal static void RequireUnit(string id)
    {
        if (!IsUnit(id)) throw new EngagementError("unit_missing", "Choose Harbour, Ridge or Plains.", 404);
    }

    internal static EnterpriseDiscovery NewDiscovery() => new("Intake lead", 12,
        "Spreadsheet intake, evidence review, partner sign-off and receipt verification",
        "Hold ambiguous owners and incomplete dependencies for manual review",
        ["Reconciled source rows", "One receipt per release revision", "Correct handoffs", "Avoidable touches in the scripted cohort"],
        [
            new("scope", "Scope records to one unit", "Overlapping IDs"),
            new("evidence", "Reopen evidence-dependent reviews", "Stale policy decision"),
            new("compare", "Compare individual allocations", "Equal-total swap"),
            new("receipt", "Recover the original release", "Receipt lookup after restart"),
            new("go", "Hold cutover until dependencies are resolved", "Cutover gate")
        ],
        [new("held-row-owner", "Who owns ambiguous source rows?", true)]);

    internal async Task<EnterpriseState> Read(string unit)
    {
        RequireUnit(unit);
        return Scope(unit, (await engagements.Read(unit)).Enterprise);
    }

    internal Task<T> Change<T>(string unit, Func<EngagementWorkspace, EnterpriseState, T> change)
    {
        RequireUnit(unit);
        return engagements.Change(unit, workspace => change(workspace, workspace.Enterprise = Scope(unit, workspace.Enterprise)));
    }

    internal Task<EnterpriseDiscovery> Resolve(string unit, string actor, DiscoveryResolution input) =>
        Change(unit, (_, state) =>
        {
            var reason = RequiredText(input.Reason);
            var index = Array.FindIndex(state.Discovery.Decisions, decision => decision.Id == input.Decision);
            if (index < 0) throw new EngagementError("decision_missing", "Choose a discovery decision.", 404);
            var decisions = state.Discovery.Decisions.ToArray();
            decisions[index] = decisions[index] with { Resolution = reason, Actor = actor };
            return state.Discovery = state.Discovery with { Decisions = decisions };
        });

    internal static string RequiredText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 160)
            throw new EngagementError("reason_required", "Record a reason of up to 160 characters.", 400);
        return value.Trim();
    }
}

internal sealed record EnterprisePolicy(int Revision = 1, int DeadlineMinutes = 30,
    string CashReviewer = "sam", bool BankNeedsFee = false);
internal sealed record PolicyEdit(int Revision, int DeadlineMinutes, string CashReviewer, bool BankNeedsFee, bool Preview = false);

internal sealed partial class EnterpriseState
{
    public List<EnterprisePolicy> Policies { get; init; } = [new()];
    public EnterprisePolicy Policy => Policies[^1];
}

internal sealed partial class EnterpriseStore
{
    internal async Task<EnterprisePolicy> Policy(string unit, string actor, PolicyEdit input)
    {
        if (input.DeadlineMinutes is < 5 or > 1440 || input.CashReviewer is not ("sam" or "lee"))
            throw new EngagementError("invalid_policy", "Choose the assigned reviewer and a deadline between 5 and 1440 minutes.", 400);
        if (input.Preview) return ProposedPolicy(await Read(unit), input);
        return await Change(unit, (workspace, state) =>
        {
            var previous = state.Policy;
            var proposed = ProposedPolicy(state, input);
            state.Policies.Add(proposed);
            state.ChangeMarkers.Add(new(workspace.Now, "Policy", proposed.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            for (var i = 0; i < workspace.Cases.Count; i++)
            {
                var row = workspace.Cases[i];
                var adjusted = row with { Due = row.Due.AddMinutes(proposed.DeadlineMinutes - previous.DeadlineMinutes) };
                workspace.Cases[i] = adjusted;
                var cash = adjusted.Tasks.SingleOrDefault(task => task.Id == "cash");
                if (cash is null || previous.CashReviewer == proposed.CashReviewer && previous.BankNeedsFee == proposed.BankNeedsFee)
                    continue;
                ApplyCashPolicy(unit, cash, proposed);
                var evidence = EngagementStore.References(adjusted, cash);
                cash.State = evidence is null ? "Manual review" : "Reopened";
                cash.Version++;
                cash.Approval = null;
                cash.SubmittedEvidence = [];
                adjusted.Revision++;
                adjusted.History.Add(new(Guid.NewGuid(), "Policy reopening", cash.Id, actor, workspace.Now,
                    "Cash routing or required evidence changed", evidence ?? []));
            }
            return proposed;
        });
    }

    internal static void ApplyCashPolicy(string unit, EngagementTask task, EnterprisePolicy policy)
    {
        task.Assignee = unit + "-" + policy.CashReviewer;
        task.Dependencies = policy.BankNeedsFee ? ["B", "F"] : ["B"];
    }

    private static EnterprisePolicy ProposedPolicy(EnterpriseState state, PolicyEdit input)
    {
        if (state.Policy.Revision != input.Revision)
            throw new EngagementError("stale_policy", "Review the current unit policy first.");
        return new(state.Policy.Revision + 1, input.DeadlineMinutes, input.CashReviewer, input.BankNeedsFee);
    }
}

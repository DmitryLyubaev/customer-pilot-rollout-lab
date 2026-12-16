internal sealed record ContextGuide(string Id, string Kind, string Reference, string Explanation, string Destination,
    Guid? Operation = null);
internal sealed record DismissGuide(string Id);

internal sealed partial class EnterpriseState
{
    public HashSet<string> GuidanceDismissals { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    private static ContextGuide[] Guides(EngagementWorkspace workspace, EnterpriseState state)
    {
        var stamp = Candidate(state);
        var suggestions = Map(state).Holds.Select(hold => new ContextGuide(
            $"mapping/{hold.Source}/{stamp}", "mapping", hold.Source, hold.Reason, "onboarding")).ToList();
        foreach (var row in workspace.Cases)
        {
            if (row.SignOffs.Count > 0 && row.SignOffs.All(signoff => signoff.Revision != row.Revision))
                suggestions.Add(new($"review/{row.Id}/{row.Revision}", "review", row.Id,
                    "Current evidence superseded partner sign-off. Review the changed schedules and record a fresh approval.", "review"));
            foreach (var receipt in row.Receipts.Where(receipt => state.ReceiptPending(receipt.Operation)))
                suggestions.Add(new($"receipt/{receipt.Operation}", "receipt", row.Id,
                    "A receipt is still unverified. Look up the original operation before releasing another revision.", "support", receipt.Operation));
        }
        return suggestions.ToArray();
    }

    private static string Dismissal(string actor, string key) => actor + "/" + key;

    internal Task<ContextGuide> Dismiss(string unit, string actor, DismissGuide input) => Change(unit, (workspace, state) =>
    {
        var guide = Guides(workspace, state).SingleOrDefault(item => item.Id == input.Id) ??
            throw new EngagementError("stale_guidance", "The evidence changed. Read the current guidance.");
        state.GuidanceDismissals.Add(Dismissal(actor, guide.Id));
        return guide;
    });
}

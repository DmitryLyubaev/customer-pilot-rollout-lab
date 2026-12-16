internal sealed record RemediationInput(string Reference, string Stamp, string Action, string Decision,
    string Reason, Guid? Operation = null);
internal sealed record RemediationDecision(Guid Id, string Reference, string Stamp, string Action, string Decision,
    string Reason, string Actor, DateTimeOffset At, Guid? Operation);

internal sealed partial class EnterpriseState
{
    public List<RemediationDecision> RemediationHistory { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    internal Task<RemediationDecision> RecordRemediation(string unit, string actor, RemediationInput input) =>
        Change(unit, (workspace, state) =>
        {
            var evidence = ReadEvidence(unit, input.Reference, workspace);
            if (evidence.Stamp != input.Stamp)
                throw new EngagementError("stale_support", "Evidence moved. Read a fresh investigation before recording a decision.");
            if (input.Decision is not ("Accepted" or "Declined"))
                throw new EngagementError("decision_required", "Choose Accept or Decline.", 400);

            var supported = input.Action switch
            {
                "manual_review" => evidence.MissingDependencies.Length > 0,
                "refresh_review" => evidence.StaleSignOff,
                "lookup_receipt" => input.Operation.HasValue && evidence.LostReplies.Contains(input.Operation.Value),
                "investigate" => true,
                _ => false
            };
            if (!supported || input.Action != "investigate" && (evidence.Conflicts.Length > 0 || evidence.Unknowns.Length > 0))
                throw new EngagementError("action_hold", "The proposed action is unsupported by current evidence.");
            var reason = RequiredText(input.Reason);
            var prior = state.RemediationHistory.LastOrDefault(record => record.Reference == input.Reference &&
                record.Stamp == input.Stamp && record.Action == input.Action && record.Actor == actor && record.Operation == input.Operation);
            if (prior is not null && prior.Decision == input.Decision && prior.Reason == reason) return prior;
            var decision = new RemediationDecision(Guid.NewGuid(), input.Reference, input.Stamp, input.Action,
                input.Decision, reason, actor, workspace.Now, input.Operation);
            state.RemediationHistory.Add(decision);
            return decision;
        });
}

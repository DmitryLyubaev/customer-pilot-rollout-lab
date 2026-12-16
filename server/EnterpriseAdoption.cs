internal sealed record AdoptionEvent(string Id, string Workflow, string Kind, string Source,
    string Reference, string Actor, string Role, DateTimeOffset At);
internal sealed record WorkflowUsage(string Workflow, int Eligible, int Started, int Completed, int Events, int People, int RepeatPeople);
internal sealed record AdoptionEvidence(AdoptionEvent[] Events, WorkflowUsage[] Workflows);

internal sealed partial class EnterpriseState
{
    public Dictionary<string, string> IntakeActors { get; init; } = new();
    public Dictionary<Guid, string> ReceiptVerifiers { get; init; } = new();
}

internal sealed partial class EnterpriseStore
{
    private static AdoptionEvidence MeasureAdoption(string unit, EngagementWorkspace workspace, EnterpriseState state)
    {
        var baseline = state.Baseline;
        if (baseline is null) return new([], []);
        var cases = workspace.Cases.Where(row => baseline.Cohort.Contains(row.Source)).ToArray();
        var events = new List<AdoptionEvent>();
        foreach (var row in cases)
        {
            if (state.IntakeTimes.TryGetValue(row.Source, out var importedAt))
                Add("import/" + row.Source, "Import", "Imported", row, state.IntakeActors.GetValueOrDefault(row.Source, unit+"-preparer"), importedAt);
            foreach (var decision in row.History.Where(entry =>
                entry.Action is "Submit" or "Approve" or "Sign off" or "Reassign" or "Reopened" or "Policy reopening" or "Manual review"))
                Add(decision.Id.ToString(), "Review", decision.Action, row, decision.Actor, decision.At);
            foreach (var receipt in row.Receipts.Where(receipt => state.LostReplies.Contains(receipt.Operation)))
            {
                var key = receipt.Operation.ToString();
                Add("lost/" + key, "Recovery", "Lost reply", row, receipt.Actor, receipt.At);
                if (state.ReceiptVerifications.TryGetValue(receipt.Operation, out var verified))
                    Add("verified/" + key, "Recovery", "Verified receipt", row,
                        state.ReceiptVerifiers.GetValueOrDefault(receipt.Operation, receipt.Actor), verified);
            }
        }
        var inWindow = events.Where(item => item.At >= baseline.Start && item.At < baseline.End)
            .DistinctBy(item => item.Id).OrderBy(item => item.At).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
        return new(inWindow,
        [
            Usage("Import", baseline.Counts.Eligible, "Imported", "Imported"),
            Usage("Review", cases.Length, "Submit", "Sign off"),
            Usage("Recovery", inWindow.Where(item => item.Kind == "Lost reply").Select(item => item.Source).Distinct().Count(),
                "Lost reply", "Verified receipt")
        ]);

        void Add(string id, string workflow, string kind, EngagementCase row, string actor, DateTimeOffset at)
        {
            var role = actor.EndsWith("-partner") ? "Partner" : actor.EndsWith("-preparer") ? "Preparer" : "Reviewer";
            events.Add(new(id, workflow, kind, row.Source, row.Id, actor, role, at));
        }

        WorkflowUsage Usage(string workflow, int eligible, string start, string end)
        {
            var group = inWindow.Where(item => item.Workflow == workflow).ToArray();
            var people = group.GroupBy(item => item.Actor, StringComparer.Ordinal).ToArray();
            return new(workflow, eligible,
                group.Where(item => item.Kind == start).Select(item => item.Source).Distinct().Count(),
                group.Where(item => item.Kind == end).Select(item => item.Source).Distinct().Count(),
                group.Length, people.Length, people.Count(person => person.Select(item => item.Source).Distinct().Count() > 1));
        }
    }
}

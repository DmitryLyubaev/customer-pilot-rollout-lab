internal sealed record RecoveryProof(string Reference, Guid Operation, Guid? Receipt, bool Verified);
internal sealed record IncidentPrevention(string Owner, string Action);
internal sealed record IncidentReport(Guid Incident, string Unit, string Status, DateTimeOffset AsOf,
    string Scope, string Impact, string Cause, string Workaround, IncidentEntry[] Timeline,
    ChangeMarker[] Changes, RecoveryProof[] Recovery, string[] Unresolved,
    IncidentPrevention Prevention, string CustomerSummary);

internal sealed partial class EnterpriseStore
{
    private static IncidentReport? Report(string unit, EngagementWorkspace workspace, EnterpriseState state,
        ChangeCorrelation correlation)
    {
        var incident = state.Incidents.LastOrDefault();
        if (incident is null) return null;
        var lost = incident.Timeline.Where(entry => entry.Kind == "Committed with lost reply")
            .Select(entry => entry.Reference).ToHashSet();
        var operations = state.ExerciseAttempts.Where(attempt => lost.Contains("operation/" + attempt.Operation))
            .DistinctBy(attempt => attempt.Operation).ToArray();
        var recovery = operations.Select(attempt =>
        {
            var receipt = workspace.Cases.Single(row => row.Id == attempt.Reference).Receipts
                .SingleOrDefault(item => item.Operation == attempt.Operation);
            return new RecoveryProof(attempt.Reference, attempt.Operation, receipt?.Id,
                receipt is not null && state.ReceiptVerifications.ContainsKey(attempt.Operation));
        }).ToArray();
        var supported = recovery.Any(item => item.Receipt.HasValue);
        var complete = incident.Status == "Resolved" && recovery.All(item => item.Verified);
        string[] unresolved = [];
        if (!supported) unresolved = ["The observations do not establish a cause."];
        else if (!complete) unresolved = ["Verify the pending receipt by its original operation before closing the incident."];
        return new(incident.Id, unit, incident.Status, incident.ClosedAt ?? workspace.Now,
            unit + " synthetic release and receipt workflow",
            $"{recovery.Count(item => !item.Verified)} unresolved linked receipt(s), {operations.Select(item => item.Reference).Distinct().Count()} affected case(s) with confirmed response loss.",
            supported ? "The simulated partner committed the report. A lost reply prevented immediate verification." :
                "The cause is under investigation. Correlated observations remain hypotheses.",
            "Keep new releases held as needed. Look up the exact operation before considering a retry.",
            incident.Timeline.ToArray(), incident.ClosedChanges ?? correlation.Markers, recovery, unresolved,
            new(incident.Owner, "Repeat the outage and restart drill. Alert when original receipts remain unverified beyond the objective."),
            complete && supported ? "We recovered the original receipt. Open " + string.Join(", ", recovery.Select(item => item.Reference).Distinct()) +
                " and confirm it shows a verified release receipt." :
                "We are checking the reported release. Please keep your report reference and check its status when support confirms recovery.");
    }
}

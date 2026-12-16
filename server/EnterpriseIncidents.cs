internal sealed record IncidentCommand(Guid Id, string Action, string? Owner = null, string? Reason = null);
internal sealed record IncidentEntry(DateTimeOffset At, string Actor, string Kind, string Detail, string? Reference = null);
internal sealed class UnitIncident
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Unit { get; init; }
    public required DateTimeOffset Opened { get; init; }
    public required DateTimeOffset Deadline { get; init; }
    public string? ProductVersion { get; init; }
    public DateTimeOffset? ClosedAt { get; set; }
    public ChangeMarker[]? ClosedChanges { get; set; }
    public string Severity { get; set; } = "Moderate";
    public string Status { get; set; } = "Open";
    public string Owner { get; set; } = "Primary support";
    public List<Guid> Alerts { get; init; } = [];
    public List<IncidentEntry> Timeline { get; init; } = [];
}

internal sealed partial class EnterpriseState
{
    public List<UnitIncident> Incidents { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    private static void GroupAlert(string unit, EnterpriseState state, SignalAlert alert, string actor)
    {
        var incident = state.Incidents.LastOrDefault(item => item.Status != "Resolved");
        if (incident is null)
        {
            incident = new UnitIncident { Unit = unit, Opened = alert.At, Deadline = alert.At.AddMinutes(15), ProductVersion = ProductRelease.Version };
            state.Incidents.Add(incident);
            incident.Timeline.Add(new(alert.At, actor, "Opened", "Primary support owns this unit's incident."));
        }
        if (alert.Kind is "Slow partner" or "Missing telemetry" or "Response loss") incident.Severity = "High";
        incident.Alerts.Add(alert.Id);
        incident.Timeline.Add(new(alert.At, actor, "Alert", alert.Kind, "signal/" + alert.Id));
    }

    internal Task<UnitIncident> UpdateIncident(string unit, string actor, IncidentCommand input) => Change(unit, (workspace, state) =>
    {
        var incident = state.Incidents.LastOrDefault();
        if (incident is null || incident.Id != input.Id)
            throw new EngagementError("incident_missing", "Open the current incident for this unit.", 404);
        if (incident.Status == "Resolved")
            throw new EngagementError("incident_closed", "This incident is resolved.");
        switch (input.Action)
        {
            case "acknowledge":
                if (incident.Status == "Open")
                {
                    incident.Status = "Acknowledged";
                    incident.Timeline.Add(new(workspace.Now, actor, "Acknowledged", incident.Owner + " acknowledged the incident."));
                }
                break;
            case "escalate":
                if (workspace.Now < incident.Deadline)
                    throw new EngagementError("deadline_pending", "The simulated escalation deadline has not elapsed.");
                if (incident.Timeline.All(entry => entry.Kind != "Escalated"))
                {
                    incident.Status = "Escalated";
                    incident.Timeline.Add(new(workspace.Now, actor, "Escalated", "The incident exceeded its 15-minute response deadline."));
                }
                break;
            case "handoff":
                if (input.Owner is not ("Primary support" or "Next shift"))
                    throw new EngagementError("owner_required", "Choose a synthetic support team.", 400);
                var reason = RequiredText(input.Reason);
                if (incident.Owner == input.Owner) return incident;
                incident.Owner = input.Owner;
                incident.Timeline.Add(new(workspace.Now, actor, "Handoff", input.Owner + " · " + reason));
                break;
            case "resolve":
                var lastFault = incident.Timeline.FindLastIndex(entry =>
                    entry.Kind is "Alert" or "Exercise changed" or "Committed with lost reply" or "Unavailable before send");
                var normal = incident.Timeline.FindLastIndex(entry => entry.Kind == "Normal observation");
                if (normal < 0 || normal <= lastFault || state.LastSignal is not { Profile: "normal" } ||
                    state.Exercise is not { Mode: "off", Paused: false } || DescribeHealth(unit, workspace, state).Unresolved > 0)
                    throw new EngagementError("incident_hold", "Verify the recovery sample and resolve all unverified receipts first.");
                incident.Status = "Resolved";
                incident.ClosedAt = workspace.Now;
                incident.ClosedChanges = ChangeTimeline(workspace, state);
                incident.Timeline.Add(new(workspace.Now, actor, "Resolved", RequiredText(input.Reason)));
                break;
            default:
                throw new EngagementError("invalid_incident_action", "Choose acknowledge, escalate, handoff or resolve.", 400);
        }
        return incident;
    });
}

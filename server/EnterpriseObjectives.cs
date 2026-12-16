internal sealed record ObjectiveConfig(int Revision = 1, int WindowMinutes = 30, int VerificationPercent = 95,
    int BacklogMinutes = 30, int SustainMinutes = 5);
internal sealed record ObjectiveMeasure(string State, double? Observed, int Target, int Denominator, DateTimeOffset? Since);
internal sealed record ObjectiveView(ObjectiveConfig Config, ObjectiveMeasure Verification, ObjectiveMeasure Backlog);

internal sealed partial class EnterpriseState
{
    public ObjectiveConfig Objectives { get; set; } = new();
    public Dictionary<string, DateTimeOffset> ObjectiveBreachSince { get; init; } = new();
}

internal sealed partial class EnterpriseStore
{
    internal async Task<object> Operations(string unit)
    {
        var workspace = await engagements.Read(unit);
        var state = Scope(unit, workspace.Enterprise);
        var health = DescribeHealth(unit, workspace, state);
        var correlation = await Correlate(unit, workspace, state);
        return new { health, objectives = DescribeObjectives(workspace, state, health), signal = DescribeSignal(state),
            incident = state.Incidents.LastOrDefault(), correlation, report = Report(unit, workspace, state, correlation),
            exercise = new ExerciseView(state.Exercise, state.ExerciseAttempts.ToArray(), OutageLimit, SlowMilliseconds) };
    }

    internal Task<ObjectiveConfig> SetObjectives(string unit, ObjectiveConfig input) => Change(unit, (_, state) =>
    {
        if (input.Revision != state.Objectives.Revision)
            throw new EngagementError("stale_objectives", "Review the current objectives before editing.");
        if (input.WindowMinutes is < 1 or > 1440 || input.VerificationPercent is < 1 or > 100 ||
            input.BacklogMinutes is < 1 or > 1440 || input.SustainMinutes is < 1 or > 60)
            throw new EngagementError("invalid_objectives", "Use valid positive minutes and a verification target from 1 to 100.", 400);
        state.ObjectiveBreachSince.Clear();
        return state.Objectives = input with { Revision = input.Revision + 1 };
    });

    internal Task<ObjectiveView> CheckObjectives(string unit) => Change(unit, (workspace, state) =>
        DescribeObjectives(workspace, state, DescribeHealth(unit, workspace, state), record: true));

    private static ObjectiveView DescribeObjectives(EngagementWorkspace workspace, EnterpriseState state, UnitHealth health, bool record = false)
    {
        var config = state.Objectives;
        var windowStart = workspace.Now.AddMinutes(-config.WindowMinutes);
        var receipts = workspace.Cases.SelectMany(row => row.Receipts).Where(receipt => receipt.At >= windowStart).ToArray();
        var verified = receipts.Count(receipt => !state.ReceiptPending(receipt.Operation));
        var observed = receipts.Length == 0 ? (double?)null : (double)verified * 100 / receipts.Length;
        var backlog = health.Cases.Length == 0 ? (int?)null : health.OldestMinutes ?? 0;
        return new(config,
            Measure("verification", observed, config.VerificationPercent, receipts.Length, observed < config.VerificationPercent),
            Measure("backlog", backlog, config.BacklogMinutes, health.Cases.Length, backlog > config.BacklogMinutes));

        ObjectiveMeasure Measure(string key, double? value, int target, int denominator, bool breach)
        {
            if (!breach)
            {
                if (record) state.ObjectiveBreachSince.Remove(key);
                return new(value.HasValue ? "Healthy" : "No data", value, target, denominator, null);
            }
            var since = state.ObjectiveBreachSince.GetValueOrDefault(key, workspace.Now);
            if (record) state.ObjectiveBreachSince.TryAdd(key, since);
            var status = Age(workspace.Now, since) >= config.SustainMinutes ? "Breached" : "Breaching";
            return new(status, value, target, denominator, since);
        }
    }
}

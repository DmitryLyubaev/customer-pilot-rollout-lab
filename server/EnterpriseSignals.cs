internal sealed record SignalRequest(string Profile);
internal sealed record NormalPeriod(int Attempts, int Verified, int P95Minutes, int MinimumSamples);
internal sealed record SignalSample(DateTimeOffset At, string Profile, int Arrivals, int Attempts,
    int Verified, int? P95Minutes, bool TelemetryPresent);
internal sealed record SignalAlert(Guid Id, string Kind, DateTimeOffset At, int Notifications = 1);
internal sealed record SignalView(NormalPeriod Baseline, SignalSample? Current, string Classification, SignalAlert[] Alerts);

internal sealed partial class EnterpriseState
{
    public SignalSample? LastSignal { get; set; }
    public SignalAlert? ActiveSignal { get; set; }
    public List<SignalAlert> SignalHistory { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    private static readonly NormalPeriod Normal = new(8, 8, 2, 5);

    internal Task<SignalView> Observe(string unit, string actor, SignalRequest input) => Change(unit, (workspace, state) =>
    {
        var sample = input.Profile switch
        {
            "normal" => new SignalSample(workspace.Now, input.Profile, 8, 8, 8, 2, true),
            "slow" => new SignalSample(workspace.Now, input.Profile, 8, 8, 3, 8, true),
            "burst" => new SignalSample(workspace.Now, input.Profile, 24, 8, 8, 2, true),
            "missing" => new SignalSample(workspace.Now, input.Profile, 8, 0, 0, null, false),
            "low-sample" => new SignalSample(workspace.Now, input.Profile, 2, 2, 1, 9, true),
            _ => throw new EngagementError("invalid_profile", "Choose a synthetic observation profile.", 400)
        };
        state.LastSignal = sample;
        var kind = Classify(sample);
        if (kind == "Normal")
        {
            var open = state.Incidents.LastOrDefault(item => item.Status != "Resolved");
            if (open is not null && open.Timeline.LastOrDefault()?.Kind != "Normal observation")
                open.Timeline.Add(new(workspace.Now, actor, "Normal observation", "The local recovery sample met the seeded normal period."));
            state.ActiveSignal = null;
        }
        else if (kind != "Insufficient samples" && state.ActiveSignal?.Kind != kind)
        {
            var open = state.Incidents.LastOrDefault(incident => incident.Status != "Resolved");
            var prior = state.SignalHistory.LastOrDefault(alert => alert.Kind == kind && open?.Alerts.Contains(alert.Id) == true);
            if (prior is null)
            {
                prior = new(Guid.NewGuid(), kind, workspace.Now);
                state.SignalHistory.Add(prior);
                GroupAlert(unit, state, prior, actor);
            }
            state.ActiveSignal = prior;
        }
        return DescribeSignal(state);
    });

    private static SignalView DescribeSignal(EnterpriseState state) => new(Normal, state.LastSignal,
        state.LastSignal is { } sample ? Classify(sample) : "No observation",
        state.ActiveSignal is { } alert ? [alert] : []);

    private static string Classify(SignalSample sample)
    {
        if (!sample.TelemetryPresent) return "Missing telemetry";
        if (sample.Attempts < Normal.MinimumSamples) return "Insufficient samples";
        if (sample.P95Minutes > Normal.P95Minutes * 2 && sample.Verified < sample.Attempts) return "Slow partner";
        if (sample.Arrivals > Normal.Attempts * 2) return "Demand burst";
        return "Normal";
    }
}

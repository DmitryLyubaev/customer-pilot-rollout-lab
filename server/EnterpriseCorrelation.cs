internal static class ProductRelease
{
    internal static readonly string Version = ReadVersion();

    private static string ReadVersion()
    {
        using var file = new StreamReader(typeof(ProductRelease).Assembly.GetManifestResourceStream("PilotRollout.Version")!);
        return file.ReadToEnd().Trim();
    }
}

internal sealed record ChangeMarker(DateTimeOffset At, string Kind, string Revision);
internal sealed record ControlComparison(string Unit, string Mode, int ReleaseAttempts, bool ActiveIncident);
internal sealed record ChangeCorrelation(string Version, string Assessment, ChangeMarker[] Markers, ControlComparison? Control);

internal sealed partial class EnterpriseState
{
    public List<ChangeMarker> ChangeMarkers { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    private async Task<ChangeCorrelation> Correlate(string unit, EngagementWorkspace workspace, EnterpriseState state)
    {
        ControlComparison? control = null;
        if (unit == "harbour")
        {
            var comparison = await engagements.Read("plains");
            var details = Scope("plains", comparison.Enterprise);
            control = new("plains", details.Mode, comparison.Cases.Sum(row => row.Receipts.Count),
                details.Incidents.Any(item => item.Status != "Resolved"));
        }
        return new(ProductRelease.Version, "Hypothesis", ChangeTimeline(workspace, state), control);
    }

    private static ChangeMarker[] ChangeTimeline(EngagementWorkspace workspace, EnterpriseState state)
    {
        var active = state.Incidents.LastOrDefault();
        return state.ChangeMarkers.Concat(state.CutoverHistory.Select(checkpoint =>
            new ChangeMarker(checkpoint.At, "Rollout " + checkpoint.Status, checkpoint.Candidate)))
            .Append(new(active?.Opened ?? workspace.Now, "Observed application", active?.ProductVersion ?? ProductRelease.Version))
            .OrderBy(marker => marker.At).ToArray();
    }
}

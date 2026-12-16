using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

internal sealed class EnterpriseMetrics(EnterpriseStore store, ILogger<EnterpriseMetrics> logger) : BackgroundService
{
    internal const string MeterName = "PilotRollout.Enterprise";
    private readonly Meter meter = new(MeterName);
    private readonly ConcurrentDictionary<string, UnitHealth> health = new();

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        Observe("pilot.backlog", row => row.Backlog);
        Observe("pilot.unresolved.receipts", row => row.Unresolved);
        Observe("pilot.verified.receipts", row => row.Verified);
        Observe("pilot.oldest.pending.minutes", row => row.OldestMinutes);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stop))
            foreach (var unit in new[] { "harbour", "ridge", "plains" })
            {
                try { health[unit] = await store.MetricsHealth(unit); }
                catch (Npgsql.NpgsqlException error)
                {
                    health.TryRemove(unit, out _);
                    logger.LogWarning(error, "Aggregate metrics unavailable for local unit {Unit}", unit);
                }
            }
    }

    private void Observe(string name, Func<UnitHealth, int?> read) =>
        meter.CreateObservableGauge(name, () => health.Values.SelectMany(row => read(row) is { } value
            ? new[] { new Measurement<int>(value, new KeyValuePair<string, object?>("unit", row.Unit)) }
            : []));

    public override void Dispose()
    {
        meter.Dispose();
        base.Dispose();
    }
}

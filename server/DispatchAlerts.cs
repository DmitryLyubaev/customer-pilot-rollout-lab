using Npgsql;
using static BookingStore;

internal sealed record ClockAdvance(int Seconds);
internal sealed record Incident(string Reference, string Depot, long Seconds, string Action, string? TraceId);
internal sealed record Alerts(Incident? Oldest, long Open, long Total);

internal sealed partial class DispatchStore
{
    public async Task<Alerts> AlertsAsync(int? seconds = null)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        if (seconds != null)
        {
            if (seconds is < 0 or > 86400) throw new RolloutConflict("Advance by zero to 86400 seconds.");
            await ExecuteAsync(db, tx, default, "UPDATE dispatch_clock SET seconds=seconds+$1", seconds.Value);
            await ExecuteAsync(db, tx, default, """
                INSERT INTO dispatch_alert(reference,raised_at)
                SELECT reference,seconds FROM dispatch_intent CROSS JOIN dispatch_clock
                WHERE state <> 'Linked' AND seconds-opened_at >= 300 FOR UPDATE OF dispatch_intent
                ON CONFLICT DO NOTHING
                """);
        }
        var oldest = (await ReadAsync(db, tx, default, """
            SELECT i.reference,v.depot,c.seconds-i.opened_at,i.state,i.send_trace
            FROM dispatch_intent i JOIN dispatch_visit v USING(reference) CROSS JOIN dispatch_clock c
            WHERE i.state <> 'Linked' ORDER BY i.opened_at,i.created_at LIMIT 1
            """, r => new Incident(r.GetString(0), r.GetString(1), r.GetInt64(2), r.GetString(3) switch
            {
                "Checking" => "Look up the original job before sending anyone.",
                "Conflict" => "Ask the partner to verify the route and visit.",
                "Queued" => "Check worker availability.",
                _ => "Review the booking with support."
            }, BookingTelemetry.TraceId(r.IsDBNull(4) ? null : r.GetString(4))))).SingleOrDefault();
        var alerts = (await ReadAsync(db, tx, default, """
            SELECT count(*) FILTER(WHERE resolved_at IS NULL),count(*) FROM dispatch_alert
            """, r => new Alerts(oldest, r.GetInt64(0), r.GetInt64(1)))).Single();
        await tx.CommitAsync();
        return alerts;
    }
}

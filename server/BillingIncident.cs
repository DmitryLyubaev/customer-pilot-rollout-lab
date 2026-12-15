using Npgsql;
using static BookingStore;

internal sealed record BillingIncident(Guid Operation, string Visit, string? Owner, int Alerts,
    DateTimeOffset OpenedAt, DateTimeOffset LastConfirmedAt, DateTimeOffset LastObservedAt, DateTimeOffset? ResolvedAt);
internal sealed record IncidentSweep(int AdvanceSeconds = 0);
internal sealed record ClaimInvoice(Guid Operation);

internal sealed partial class BillingStore
{
    internal async Task<BillingIncident[]> Sweep(string provider, int advanceSeconds)
    {
        if (advanceSeconds is < 0 or > 600) throw new RolloutConflict("Advance between zero and 600 simulated seconds.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db,tx,provider);
        await ExecuteAsync(db, tx, default, """
            INSERT INTO billing_incident(provider,operation,last_confirmed_at)
            SELECT provider,operation,created_at FROM billing_intent
            WHERE provider=$1 AND state='Unresolved'
              AND created_at <= clock_timestamp() + make_interval(secs => $2 - 60)
            ON CONFLICT(provider,operation) DO UPDATE SET alerts=billing_incident.alerts+1,
                last_observed_at=clock_timestamp()
            """,provider,advanceSeconds);
        var incidents = await Incidents(db,tx,provider);
        await tx.CommitAsync();
        return incidents;
    }

    internal async Task<BillingIncident[]> ReadIncidents(string provider)
    {
        await using var db = await source.OpenConnectionAsync();
        return await Incidents(db,null,provider);
    }

    internal async Task<BillingIncident> Claim(string provider, Guid operation, string actor)
    {
        if (actor is not ("Sam" or "Lee")) throw new RolloutConflict("Select a synthetic support operator.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db,tx,provider);
        await ExecuteAsync(db,tx,default, """
            UPDATE billing_incident SET owner=$3 WHERE provider=$1 AND operation=$2 AND resolved_at IS NULL AND owner IS NULL
            """,provider,operation,actor);
        var incident = (await Incidents(db,tx,provider)).SingleOrDefault(row => row.Operation == operation);
        if (incident == null || incident.Owner != actor || incident.ResolvedAt != null)
            throw new RolloutConflict("This incident is closed or already has an owner.");
        await tx.CommitAsync();
        return incident;
    }

    private static async Task<BillingIncident[]> Incidents(NpgsqlConnection db, NpgsqlTransaction? tx, string provider) =>
        (await ReadAsync(db,tx,default, """
            SELECT i.operation,w.visit,i.owner,i.alerts,i.opened_at,i.last_confirmed_at,i.last_observed_at,i.resolved_at
            FROM billing_incident i JOIN billing_intent w ON w.provider=i.provider AND w.operation=i.operation
            WHERE i.provider=$1 ORDER BY i.opened_at,i.operation
            """, r => new BillingIncident(r.GetGuid(0),r.GetString(1),r.IsDBNull(2) ? null : r.GetString(2),
                r.GetInt32(3),r.GetFieldValue<DateTimeOffset>(4),r.GetFieldValue<DateTimeOffset>(5),
                r.GetFieldValue<DateTimeOffset>(6),r.IsDBNull(7) ? null : r.GetFieldValue<DateTimeOffset>(7)),provider)).ToArray();
}

internal sealed partial class BillingDesk
{
    internal Task<BillingIncident[]> Incidents(string provider)
    {
        RequireProvider(provider);
        return store.ReadIncidents(provider);
    }

    internal Task<BillingIncident[]> Sweep(string provider, IncidentSweep input)
    {
        RequireProvider(provider);
        return store.Sweep(provider,input.AdvanceSeconds);
    }

    internal Task<BillingIncident> Claim(string provider, ClaimInvoice input, string actor)
    {
        RequireProvider(provider);
        return store.Claim(provider,input.Operation,actor);
    }
}

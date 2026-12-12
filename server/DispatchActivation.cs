using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record DecisionRequest(string Depot, string Evidence, bool Approved, string Reason);
internal sealed record ActivationRequest(string Depot, long DecisionId);
internal sealed record Decision(long Id, string Depot, long DraftId, string Evidence, bool Approved, string Reason,
    string Supervisor, DateTime DecidedAt, string Contract);
internal sealed record DispatchPilot(List<string> Active, List<Decision> Decisions, bool DeliveryEnabled,
    Dictionary<string, long> ActiveDrafts);

internal sealed partial class DispatchStore
{
    private bool DeliveryEnabled => lifetime == null ||
        (lifetime.ApplicationStarted.IsCancellationRequested && !lifetime.ApplicationStopping.IsCancellationRequested);

    private static async Task RequireDepot(NpgsqlConnection db, NpgsqlTransaction tx, string depot, DispatcherClient? client)
    {
        await LockPilot(db, tx);
        if (depot is not ("North" or "South")) throw new RolloutConflict("Choose North or South.");
        if (depot == "South" && (client == null || !(await Reconcile(db, tx, await client.Book())).Eligible))
            throw new RolloutConflict("Reconcile all three North pilot visits before expanding to South.");
        if (await ScalarAsync(db, tx, default,
            "SELECT 1 FROM dispatch_activation WHERE depot=$1 AND ended_at IS NULL", depot) != null)
            throw new RolloutConflict("The depot is already active.");
    }

    private static Task<List<Decision>> Decisions(NpgsqlConnection db, NpgsqlTransaction? tx) =>
        ReadAsync(db, tx, default, """
            SELECT d.id,depot,d.draft_id,evidence,approved,reason,supervisor,decided_at,c.contract
            FROM dispatch_decision d JOIN dispatch_check c ON c.id=d.check_id ORDER BY d.id DESC
            """, r => new Decision(r.GetInt64(0),r.GetString(1),r.GetInt64(2),r.GetString(3),r.GetBoolean(4),
                r.GetString(5),r.GetString(6),r.GetDateTime(7),r.GetString(8)));

    public async Task<DispatchPilot> Pilot()
    {
        await using var db = await source.OpenConnectionAsync();
        var active = await ReadAsync(db, null, default, """
            SELECT a.depot,d.draft_id FROM dispatch_activation a JOIN dispatch_decision d ON d.id=a.decision_id
            WHERE ended_at IS NULL ORDER BY a.depot
            """, r => (Depot: r.GetString(0), Draft: r.GetInt64(1)));
        return new(active.Select(a => a.Depot).ToList(), await Decisions(db, null), DeliveryEnabled,
            active.ToDictionary(a => a.Depot, a => a.Draft));
    }

    public async Task<Decision> Decide(DecisionRequest input, DispatcherClient? client = null)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await RequireDepot(db, tx, input.Depot, client);
        var preview = await Preview(db, tx);
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Evidence != preview.Evidence || !preview.Passed)
            throw new RolloutConflict("Review the current passing examples and record a reason.");
        await ExecuteAsync(db, tx, default, """
            INSERT INTO dispatch_decision(depot,draft_id,check_id,evidence,preview,approved,reason)
            VALUES ($1,$2,$3,$4,$5::jsonb,$6,$7)
            """, input.Depot, preview.DraftId, preview.CheckId, preview.Evidence,
            JsonSerializer.Serialize(preview, Json), input.Approved, input.Reason.Trim());
        var decision = (await Decisions(db, tx)).First();
        await tx.CommitAsync();
        return decision;
    }

    public async Task<Decision> Activate(ActivationRequest input, DispatcherClient? client = null)
    {
        if (!DeliveryEnabled) throw new RolloutConflict("Delivery is disabled in this build.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await RequireDepot(db, tx, input.Depot, client);
        var latest = (await Decisions(db, tx)).FirstOrDefault(d => d.Depot == input.Depot);
        var current = await Preview(db, tx);
        if (client != null && (await client.Capabilities() is not { Lookup: true, CanDeliver: true, Contract: "dispatch-1" } ||
            await client.Book() == null))
            throw new RolloutConflict("Restore partner lookup and rerun preflight before activation.");
        if (latest is not { Approved: true } || latest.Id != input.DecisionId || latest.Evidence != current.Evidence ||
            await ScalarAsync(db, tx, default, "SELECT 1 FROM dispatch_activation WHERE decision_id=$1", input.DecisionId) != null)
            throw new RolloutConflict("Obtain fresh approval for this depot and configuration.");
        await ExecuteAsync(db, tx, default,
            "INSERT INTO dispatch_activation(decision_id,depot) VALUES ($1,$2)", latest.Id, latest.Depot);
        await tx.CommitAsync();
        return latest;
    }
}

using Npgsql;
using static BookingStore;

internal sealed partial class DispatchStore
{
    private static async Task<Preflight> LatestCheck(NpgsqlConnection db, NpgsqlTransaction? tx) =>
        (await ReadAsync(db, tx, default, """
            SELECT id,draft_id,contract,passed,action FROM dispatch_check
            WHERE draft_id=(SELECT max(id) FROM depot_draft) AND generation=(SELECT generation FROM partner_fixture)
            ORDER BY id DESC LIMIT 1
            """, r => new Preflight(r.GetInt64(0),r.GetInt64(1),r.GetString(2),r.GetBoolean(3),r.GetString(4))))
            .SingleOrDefault() ?? new Preflight(0,0,"",false,"Run preflight for the current draft.");

    public async Task<Preflight> Checks()
    {
        await using var db = await source.OpenConnectionAsync();
        return await LatestCheck(db, null);
    }

    public async Task<Preflight> Check(long draftId, DispatcherClient partner)
    {
        var draft = await DraftAsync();
        if (draft == null || draft.Id != draftId) throw new RolloutConflict("Reload the current draft.");
        var capability = await partner.Capabilities();
        var action = capability.Contract != "dispatch-1" ? "Select dispatcher contract dispatch-1."
            : !capability.Lookup ? "Enable job lookup by external reference."
            : !capability.CanDeliver ? "Return the simulated dispatcher to Ready before launching." : "";
        foreach (var depot in draft.Rows)
        {
            if (action.Length != 0) break;
            using var route = await partner.SendAsync("routes/" + depot.Route);
            if (!route.IsSuccessStatusCode) action = $"Configure route {depot.Route} for {depot.Depot}.";
        }
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockPilot(db, tx);
        await ExecuteAsync(db, tx, default, """
            INSERT INTO dispatch_check(draft_id,contract,generation,passed,action) VALUES ($1,$2,$3,$4,$5)
            """, draftId, capability.Contract, capability.Generation, action.Length == 0, action);
        var check = await LatestCheck(db, tx);
        await tx.CommitAsync();
        return check;
    }
}

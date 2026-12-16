using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed partial class EngagementStore(NpgsqlDataSource source)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static string Team(string team) => team is "wattle" or "banksia" || EnterpriseStore.IsUnit(team)
        ? team : throw new RolloutConflict("Select a synthetic review team.");

    internal async Task<EngagementWorkspace> Read(string team)
    {
        await using var db = await source.OpenConnectionAsync();
        var rows = await ReadAsync(db,null,default,"SELECT snapshot FROM engagement_workspace WHERE team=$1",
            r => Deserialize(r.GetString(0)),Team(team));
        return rows.SingleOrDefault() ?? new();
    }

    internal async Task<ImportReconciliation> Import(string team, string csv, bool dryRun)
    {
        var input = new ImportEngagements(csv,dryRun);
        if (dryRun) return EngagementImport.Apply(await Read(team),input);
        return await Change(team,s => EngagementImport.Apply(s,input));
    }

    internal async Task<T> Change<T>(string team, Func<EngagementWorkspace,T> change)
    {
        Team(team);
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await ExecuteAsync(db,tx,default,"INSERT INTO engagement_workspace(team,snapshot) VALUES ($1,'{}'::jsonb) ON CONFLICT DO NOTHING",team);
        var current = (string)(await ScalarAsync(db,tx,default,
            "SELECT snapshot FROM engagement_workspace WHERE team=$1 FOR UPDATE",team))!;
        var state = Deserialize(current);
        var result = change(state);
        await ExecuteAsync(db,tx,default,"UPDATE engagement_workspace SET snapshot=$2::jsonb WHERE team=$1",
            team,JsonSerializer.Serialize(state,Json));
        await tx.CommitAsync();
        return result;
    }

    private static EngagementWorkspace Deserialize(string payload)
    {
        var state = JsonSerializer.Deserialize<EngagementWorkspace>(payload,Json)!;
        if (state.Enterprise is { } enterprise)
            foreach (var row in state.Cases)
                row.PendingReceiptOperation = row.Receipts.FirstOrDefault(receipt => enterprise.ReceiptPending(receipt.Operation))?.Operation;
        return state;
    }
}

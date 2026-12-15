using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record BillingBatch(Guid Id, int Total, int Checked, int Held, string? Evidence)
{
    public string Decision => Checked == Total && Held == 0 ? "CLEAR" : "HOLD";
}

internal sealed class BillingBatchStore(NpgsqlDataSource source)
{
    private const int PageSize = 250;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Item(int Ordinal, WorkOrder WorkOrder, InvoiceLine[] Observed, bool ExpectedHold);

    internal async Task<BillingBatch> Start()
    {
        var fixture = BillingDataset.Create();
        var byVisit = fixture.Preview.ToLookup(row => (row.Provider,row.Visit));
        var snapshot = fixture.Visits.Select(row => new Item(row.Ordinal,row.Order,
            byVisit[(row.Order.Provider,row.Order.Visit)].ToArray(),row.ExpectedHold)).ToArray();
        var id = Guid.NewGuid();
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await ExecuteAsync(db,tx,default,"INSERT INTO billing_batch(id,total) VALUES ($1,$2)",id,snapshot.Length);
        await ExecuteAsync(db,tx,default, """
            INSERT INTO billing_batch_item(batch_id,ordinal,provider,visit,work_order,observed,expected_hold)
            SELECT $1,r.ordinal,r."workOrder"->>'provider',r."workOrder"->>'visit',r."workOrder",r.observed,r."expectedHold"
            FROM jsonb_to_recordset($2::jsonb) AS r(ordinal integer,"workOrder" jsonb,observed jsonb,"expectedHold" boolean)
            """,id,JsonSerializer.Serialize(snapshot,Json));
        await tx.CommitAsync();
        return new(id,snapshot.Length,0,0,null);
    }

    internal async Task<BillingBatch?> Latest()
    {
        await using var db = await source.OpenConnectionAsync();
        var id = (await ReadAsync(db,null,default,
            "SELECT id FROM billing_batch ORDER BY started_at DESC,id LIMIT 1",r => r.GetGuid(0))).SingleOrDefault();
        return id == Guid.Empty ? null : await Read(id);
    }

    internal async Task<BillingBatch> Read(Guid id)
    {
        await using var db = await source.OpenConnectionAsync();
        return await Snapshot(db,null,id);
    }

    internal async Task<BillingBatch> Page(Guid id)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var cursor = await Snapshot(db,tx,id);
        if (cursor.Checked == cursor.Total) return cursor;
        var rows = await ReadAsync(db,tx,default, """
            SELECT ordinal,work_order,observed FROM billing_batch_item
            WHERE batch_id=$1 AND ordinal>$2 ORDER BY ordinal LIMIT $3
            """,r => new Item(r.GetInt32(0),JsonSerializer.Deserialize<WorkOrder>(r.GetString(1),Json)!,
                JsonSerializer.Deserialize<InvoiceLine[]>(r.GetString(2),Json)!,false),id,cursor.Checked,PageSize);
        if (rows.Count == 0 || rows.Where((row,index) => row.Ordinal != cursor.Checked + index + 1).Any())
            throw new RolloutConflict("The saved comparison has an incomplete snapshot. Keep the batch on hold.");
        var results = rows.Select(row => new
        {
            row.Ordinal,
            Line = BillingComparison.CompareRow(row.WorkOrder,row.Observed,BillingDataset.Complete)
        }).Select(row => new { row.Ordinal, row.Line.Hold, row.Line.Reason }).ToArray();
        await ExecuteAsync(db,tx,default, """
            UPDATE billing_batch_item i SET held=r.hold,result=r.reason
            FROM jsonb_to_recordset($2::jsonb) AS r(ordinal integer,hold boolean,reason text)
            WHERE i.batch_id=$1 AND i.ordinal=r.ordinal AND i.result IS NULL
            """,id,JsonSerializer.Serialize(results,Json));
        await ExecuteAsync(db,tx,default,"UPDATE billing_batch SET checked=$2,held=held+$3 WHERE id=$1",
            id,rows[^1].Ordinal,results.Count(r => r.Hold));
        var saved = await Snapshot(db,tx,id);
        await tx.CommitAsync();
        return saved;
    }

    internal async Task<BillingBatch> Finish(Guid id)
    {
        var current = await Read(id);
        while (current.Checked < current.Total) current = await Page(id);
        return current;
    }

    private static async Task<BillingBatch> Snapshot(NpgsqlConnection db, NpgsqlTransaction? tx, Guid id)
    {
        var sql = "SELECT total,checked,held FROM billing_batch WHERE id=$1" + (tx == null ? "" : " FOR UPDATE");
        var batch = (await ReadAsync(db,tx,default,sql,r => new BillingBatch(id,r.GetInt32(0),r.GetInt32(1),
            r.GetInt32(2),null),id)).SingleOrDefault() ?? throw new RolloutConflict("Choose a saved billing comparison.");
        if (batch.Checked != batch.Total) return batch;
        var evidence = await ReadAsync(db,tx,default, """
            SELECT provider,visit,held,result FROM billing_batch_item WHERE batch_id=$1 AND result IS NOT NULL ORDER BY ordinal
            """,r => new { Provider=r.GetString(0),Visit=r.GetString(1),Held=r.GetBoolean(2),Reason=r.GetString(3) },id);
        if (evidence.Count != batch.Total || evidence.Count(row => row.Held) != batch.Held)
            throw new RolloutConflict("The completed comparison failed its persisted counts. Keep the batch on hold.");
        return batch with { Evidence=BillingComparison.Digest(evidence) };
    }
}

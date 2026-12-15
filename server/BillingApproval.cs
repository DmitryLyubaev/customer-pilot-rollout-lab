using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record ReviewInvoice(string Visit, string Evidence, string Reason);
internal sealed record InvoiceApproval(Guid Id, WorkOrder Order, string Evidence, string Reason);
internal sealed record SelectInvoice(string Visit, Guid Approval, bool LoseReply = false);

internal sealed partial class BillingStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal async Task<InvoiceApproval> SaveApproval(WorkOrder order, string evidence, string reason)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db, tx, order.Provider);
        if (await Current(db, tx, order.Provider, order.Visit) != order)
            throw new RolloutConflict("Work order changed. Compare and review it again.");
        var approval = new InvoiceApproval(Guid.NewGuid(), order, evidence, reason.Trim());
        await ExecuteAsync(db, tx, default, """
            INSERT INTO billing_approval(id,provider,visit,snapshot,evidence,reason)
            VALUES ($1,$2,$3,$4::jsonb,$5,$6)
            """, approval.Id, order.Provider, order.Visit, JsonSerializer.Serialize(order,Json), evidence, approval.Reason);
        await tx.CommitAsync();
        return approval;
    }

    private static async Task LockProvider(NpgsqlConnection db, NpgsqlTransaction tx, string provider) =>
        await ScalarAsync(db, tx, default,
            "SELECT pg_advisory_xact_lock(hashtextextended(current_schema() || '/billing/' || $1,0))", provider);

    private static async Task<InvoiceApproval?> ReadApproval(NpgsqlConnection db, NpgsqlTransaction tx,
        string provider, SelectInvoice selection) =>
        (await ReadAsync(db, tx, default, """
            SELECT id,snapshot,evidence,reason FROM billing_approval WHERE provider=$1 AND visit=$2 AND id=$3
            """, r => new InvoiceApproval(r.GetGuid(0),JsonSerializer.Deserialize<WorkOrder>(r.GetString(1),Json)!,
                r.GetString(2),r.GetString(3)), provider, selection.Visit, selection.Approval)).SingleOrDefault();

    private static async Task<InvoiceApproval> FreshApproval(NpgsqlConnection db, NpgsqlTransaction tx,
        string provider, SelectInvoice selection, BillingReport report)
    {
        var approval = await ReadApproval(db, tx, provider, selection);
        if (approval == null || approval.Evidence != report.Evidence || !report.Clear ||
            report.Rows.SingleOrDefault(row => row.Visit == selection.Visit)?.Expected != approval.Order ||
            approval.Order is { Warranty: true } or { Depot: not "South" } ||
            await Current(db, tx, provider, selection.Visit) != approval.Order)
            throw new RolloutConflict("Approval is missing, out of scope or stale. Compare and review again.");
        return approval;
    }
}

using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record InvoiceOrder(Guid Operation, InvoiceLine Line, int Revision, string Mapping)
{
    internal bool Matches(InvoiceReceipt receipt) => receipt != null && receipt.Operation == Operation &&
        receipt.Line == Line && receipt.Revision == Revision && receipt.Mapping == Mapping &&
        receipt.InvoiceId is { Length: 20 } && receipt.InvoiceId.StartsWith("INV-",StringComparison.Ordinal);
}
internal sealed record InvoiceAttempt(InvoiceOrder Order, Guid Approval, string State, InvoiceReceipt? Receipt,
    string? Traceparent, DateTimeOffset OpenedAt, DateTimeOffset? VerifiedAt)
{
    public Guid Operation => Order.Operation;
}
internal sealed record FindInvoice(string Visit, Guid Operation, string? Drill = null);
internal sealed record PilotStatus(BillingControl Control, InvoiceAttempt[] Attempts, BillingDecision[] Decisions);

internal sealed partial class BillingStore
{
    internal async Task<PilotStatus> Status(string provider)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        var status = new PilotStatus(await Control(db,tx,provider), await Attempts(db,tx,provider),
            (await ReadAsync(db, tx, default, """
                SELECT action,visit,evidence,reason,recorded_at FROM billing_decision WHERE provider=$1 ORDER BY id
                """, r => new BillingDecision(r.GetString(0),r.IsDBNull(1) ? null : r.GetString(1),
                r.IsDBNull(2) ? null : r.GetString(2),r.GetString(3),r.GetFieldValue<DateTimeOffset>(4)),provider)).ToArray());
        await tx.CommitAsync();
        return status;
    }

    private static async Task<InvoiceAttempt[]> Attempts(NpgsqlConnection db, NpgsqlTransaction? tx, string provider) =>
        (await ReadAsync(db, tx, default, """
            SELECT payload,approval,state,receipt,traceparent,created_at,verified_at
            FROM billing_intent WHERE provider=$1 ORDER BY visit
            """, r => new InvoiceAttempt(JsonSerializer.Deserialize<InvoiceOrder>(r.GetString(0),Json)!,r.GetGuid(1),
                r.GetString(2),r.IsDBNull(3) ? null : JsonSerializer.Deserialize<InvoiceReceipt>(r.GetString(3),Json),
                r.IsDBNull(4) ? null : r.GetString(4),r.GetFieldValue<DateTimeOffset>(5),
                r.IsDBNull(6) ? null : r.GetFieldValue<DateTimeOffset>(6)),provider)).ToArray();

    internal static bool MatchesRegister(InvoiceAttempt[] attempts, BillingRegistry register) =>
        register.Receipts is { } receipts && attempts.Length == receipts.Length &&
        receipts.All(r => r is not null) && receipts.Select(r => r.InvoiceId).Distinct().Count() == receipts.Length &&
        attempts.All(a => a.State == "Verified" && a.Receipt != null &&
            receipts.Count(r => r == a.Receipt && a.Order.Matches(r)) == 1);

    internal async Task<(InvoiceAttempt Attempt, bool IsNew)> BeginIssue(string provider, SelectInvoice selection,
        BillingReport report, Func<Task<BillingRegistry>> getRegister, Activity? span)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db,tx,provider);
        var attempts = await Attempts(db,tx,provider);
        if (attempts.SingleOrDefault(a => a.Order.Line.Visit == selection.Visit) is { } previous)
        {
            if (previous.Approval != selection.Approval) throw new RolloutConflict("This work order already has an invoice intent.");
            return (previous,false);
        }

        var control = await Control(db,tx,provider);
        if (control.Paused || control.ActiveVisit != selection.Visit || control.Approval != selection.Approval)
            throw new RolloutConflict("Activate this exact invoice review before issuing.");
        var approval = await FreshApproval(db,tx,provider,selection,report);
        // The same provider lock also serializes edits to work orders and any other release.
        var orders = await ReadAsync(db,tx,default, """
            SELECT provider,visit,depot,payer,cents,currency,revision,mapping,warranty
            FROM billing_work_order WHERE provider=$1 ORDER BY visit
            """, ReadOrder,provider);
        if (!orders.SequenceEqual(report.Rows.Select(r => r.Expected)) ||
            !MatchesRegister(attempts,await getRegister()))
            throw new RolloutConflict("Current work orders or partner receipts need reconciliation.");
        var order = new InvoiceOrder(Guid.NewGuid(), BillingComparison.ExpectedLine(approval.Order),
            approval.Order.Revision,approval.Order.Mapping);
        span?.SetTag("billing.operation",order.Operation.ToString());
        span?.SetTag("billing.provider",provider);
        span?.SetTag("billing.visit",selection.Visit);
        var opened = (DateTimeOffset)(await ScalarAsync(db,tx,default,"SELECT clock_timestamp()") switch
        {
            DateTime value => new DateTimeOffset(value),
            _ => throw new InvalidOperationException("Database clock unavailable")
        });
        await ExecuteAsync(db, tx, default, """
            INSERT INTO billing_intent(provider,visit,operation,approval,payload,traceparent,created_at)
            VALUES ($1,$2,$3,$4,$5::jsonb,$6,$7)
            """, provider,selection.Visit,order.Operation,approval.Id,JsonSerializer.Serialize(order,Json),span?.Id,opened);
        await Log(db,tx,provider,"Issue intent",selection.Visit,order.Operation.ToString(),"Exact approved work order saved");
        await tx.CommitAsync();
        return (new(order,approval.Id,"Unresolved",null,span?.Id,opened,null),true);
    }

    internal async Task<InvoiceReceipt> VerifyReceipt(string provider, InvoiceAttempt attempt, InvoiceReceipt receipt)
    {
        if (!attempt.Order.Matches(receipt))
            throw new RolloutConflict("Receipt evidence disagrees. Keep the invoice unresolved.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db,tx,provider);
        var current = (await Attempts(db,tx,provider)).SingleOrDefault(a => a.Order.Operation == receipt.Operation);
        if (current == null || current.Order != attempt.Order ||
            (current.Receipt != null && current.Receipt != receipt))
            throw new RolloutConflict("Original receipt changed. Keep the case open for review.");
        if (current.Receipt == null)
        {
            await ExecuteAsync(db, tx, default, """
                UPDATE billing_intent SET state='Verified',receipt=$3::jsonb,verified_at=clock_timestamp()
                WHERE provider=$1 AND operation=$2
                """, provider, receipt.Operation,JsonSerializer.Serialize(receipt,Json));
            await ExecuteAsync(db,tx,default, """
                UPDATE billing_incident SET resolved_at=clock_timestamp() WHERE provider=$1 AND operation=$2 AND resolved_at IS NULL
                """,provider,receipt.Operation);
            await Log(db,tx,provider,"Verified receipt",receipt.Line.Visit,receipt.Operation.ToString(),receipt.InvoiceId);
        }
        await tx.CommitAsync();
        return receipt;
    }
}

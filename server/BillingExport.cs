using Npgsql;
using static BookingStore;

internal sealed record BillingExport(string Provider, string Evidence, BillingRow[] Rows, InvoiceReceipt[] Receipts);
internal sealed record WorkOrderAmendment(string Visit, string Payer);

internal sealed partial class BillingStore
{
    internal async Task<bool> Amend(string provider, WorkOrderAmendment input)
    {
        if (!Identifier(input.Visit) || !Identifier(input.Payer))
            throw new RolloutConflict("Supply stable visit and payer references.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db,tx,provider);
        var row = await Current(db,tx,provider,input.Visit);
        if (row == null || row.Warranty || (await Attempts(db,tx,provider)).Any(a => a.Order.Line.Visit == input.Visit))
            throw new RolloutConflict("Only an unissued billable work order may change in this rehearsal.");
        await ExecuteAsync(db,tx,default, """
            UPDATE billing_work_order SET payer=$3,revision=revision+1 WHERE provider=$1 AND visit=$2
            """,provider,input.Visit,input.Payer);
        await Log(db,tx,provider,"Revised work order",input.Visit,null,"Payer changed. Review the new source revision.");
        await tx.CommitAsync();
        return true;
    }
}

internal sealed partial class BillingDesk
{
    internal async Task<BillingExport> Export(string provider)
    {
        var report = await Compare(provider,"identity");
        var registry = await Register(provider);
        return new(provider,report.Evidence,report.Rows,registry.Receipts);
    }

    internal Task<bool> Amend(string provider, WorkOrderAmendment input)
    {
        RequireProvider(provider);
        return store.Amend(provider,input);
    }
}

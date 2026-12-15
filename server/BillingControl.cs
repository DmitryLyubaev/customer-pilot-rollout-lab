using Npgsql;
using static BookingStore;

internal sealed record BillingControl(string? ActiveVisit, Guid? Approval, bool Paused);
internal sealed record BillingDecision(string Action, string? Visit, string? Evidence, string Reason, DateTimeOffset At);

internal sealed partial class BillingStore
{
    internal async Task<bool> Activate(string provider, SelectInvoice selection, BillingReport report)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db, tx, provider);
        var approval = await FreshApproval(db, tx, provider, selection, report);
        var control = await Control(db,tx,provider);
        if (control.Paused) throw new RolloutConflict("Billing is paused for this provider.");
        await ExecuteAsync(db, tx, default, """
            INSERT INTO billing_control(provider,active_visit,approval) VALUES ($1,$2,$3)
            ON CONFLICT(provider) DO UPDATE SET active_visit=excluded.active_visit, approval=excluded.approval
            """, provider, selection.Visit, approval.Id);
        await Log(db,tx,provider,"Activate",selection.Visit,report.Evidence,approval.Reason);
        await tx.CommitAsync();
        return true;
    }

    private static async Task<BillingControl> Control(NpgsqlConnection db, NpgsqlTransaction? tx, string provider) =>
        (await ReadAsync(db, tx, default, "SELECT active_visit,approval,paused FROM billing_control WHERE provider=$1",
            r => new BillingControl(r.IsDBNull(0) ? null : r.GetString(0),
                r.IsDBNull(1) ? null : r.GetGuid(1),r.GetBoolean(2)), provider)).SingleOrDefault() ?? new(null,null,false);

    private static Task Log(NpgsqlConnection db, NpgsqlTransaction tx, string provider, string action,
        string? visit, string? evidence, string reason) => ExecuteAsync(db, tx, default, """
        INSERT INTO billing_decision(provider,action,visit,evidence,reason) VALUES ($1,$2,$3,$4,$5)
        """, provider, action, visit, evidence, reason);
}

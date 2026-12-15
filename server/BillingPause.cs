using Npgsql;
using static BookingStore;

internal sealed record BillingPause(string Action, string Reason, string? Evidence);

internal sealed partial class BillingStore
{
    internal async Task<bool> ChangePause(string provider, BillingPause input, BillingReport? report,
        Func<Task<BillingRegistry>> getRegister)
    {
        if (input.Action is not ("Pause" or "Disable" or "Resume") ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 160)
            throw new RolloutConflict("Choose a billing control action and give a short reason.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db,tx,provider);
        var control = await Control(db,tx,provider);
        if (input.Action == "Resume")
        {
            var attempts = await Attempts(db,tx,provider);
            var current = await ReadAsync(db,tx,default, """
                SELECT provider,visit,depot,payer,cents,currency,revision,mapping,warranty
                FROM billing_work_order WHERE provider=$1 ORDER BY visit
                """, ReadOrder,provider);
            if (!control.Paused || report is not { Clear: true } || input.Evidence != report.Evidence ||
                !current.SequenceEqual(report.Rows.Select(row => row.Expected)) ||
                !MatchesRegister(attempts,await getRegister()))
                throw new RolloutConflict("Reconcile fresh evidence and verify outstanding receipts before resuming.");
        }
        await ExecuteAsync(db,tx,default, """
            INSERT INTO billing_control(provider,paused) VALUES ($1,$2)
            ON CONFLICT(provider) DO UPDATE SET paused=excluded.paused,active_visit=NULL,approval=NULL
            """,provider,input.Action != "Resume");
        await Log(db,tx,provider,input.Action,control.ActiveVisit,report?.Evidence,input.Reason.Trim());
        await tx.CommitAsync();
        return true;
    }
}

internal sealed partial class BillingDesk
{
    internal async Task<bool> PauseControl(string provider, BillingPause input)
    {
        RequireProvider(provider);
        var report = input.Action == "Resume" ? await Compare(provider,"identity") : null;
        return await store.ChangePause(provider,input,report,() => Register(provider));
    }
}

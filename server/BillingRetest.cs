using Npgsql;
using static BookingStore;

internal sealed record RecordRetest(string Evidence, string Reason);

internal sealed partial class BillingDesk
{
    internal async Task<bool> Retest(string provider, RecordRetest input)
    {
        var report = await Readiness(provider);
        if (report.Decision != "GO" || report.Evidence != input.Evidence || report.Register == null)
            throw new RolloutConflict("Reconcile the current invoice register before recording the retest.");
        return await store.RecordRetest(provider,input,report.Register);
    }
}

internal sealed partial class BillingStore
{
    internal async Task<bool> RecordRetest(string provider, RecordRetest input, BillingRegistry registry)
    {
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 160)
            throw new RolloutConflict("Record the customer's retest in a short note.");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db,tx,provider);
        var control = await Control(db,tx,provider);
        if (control.Paused || !MatchesRegister(await Attempts(db,tx,provider),registry))
            throw new RolloutConflict("Billing evidence changed. Reconcile again.");
        await Log(db,tx,provider,"Customer retest",null,input.Evidence,input.Reason.Trim());
        await tx.CommitAsync();
        return true;
    }
}

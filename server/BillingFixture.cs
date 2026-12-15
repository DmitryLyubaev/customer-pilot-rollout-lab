using Npgsql;
using static BookingStore;

internal sealed class BillingFixture(BillingStore store, SouthService south, NpgsqlDataSource source,
    DispatchStore dispatch, DispatcherClient partner)
{
    internal const string Primary = "rivergum";
    private readonly SemaphoreSlim gate = new(1);
    private static readonly string[] Stages = ["GO", "SITE", "DONE"];

    internal static WorkOrder[] PrimaryOrders() => BillingProfiles.Get(Primary).Orders();

    internal static string DispatchReference(WorkOrder order) => BillingProfiles.Get(order.Provider).DispatchReference(order.Visit);

    internal async Task<bool> Prepare(string provider = Primary)
    {
        var profile = BillingProfiles.Get(provider);
        await gate.WaitAsync();
        try
        {
            await south.Prepare();
            if (!(await dispatch.Pilot()).Active.Contains("South"))
            {
                var standard = await south.PreviewMap("Standard");
                await south.Accept(new(standard.Id,"South","Finance rehearsal confirmed field mapping"));
                await south.Enable(standard.Id);
            }
            foreach (var initial in profile.Orders())
            {
                var reference = DispatchReference(initial);
                await using (var db = await source.OpenConnectionAsync())
                {
                    await using var tx = await db.BeginTransactionAsync();
                    await ExecuteAsync(db, tx, default, """
                        WITH visit AS (
                            INSERT INTO dispatch_visit VALUES ($1,'South','2026-12-09 06:00Z') ON CONFLICT DO NOTHING
                        )
                        INSERT INTO booking(account_id,reference,status) VALUES ('rivergum',$1,'Pending') ON CONFLICT DO NOTHING
                        """, reference);
                    await tx.CommitAsync();
                }
                var row = await south.Confirm(reference,"Linked");
                var latest = (await partner.Field<FieldSnapshot>($"field/{row.JobId}")).Event
                    ?? throw new RolloutConflict("The billing visit has no partner history.");
                foreach (var stage in Stages.Skip(latest.Revision - 1))
                    await partner.Field<FieldEvent>($"field/{row.JobId}", new Progress(stage));

                if (!(await store.Orders(initial.Provider)).Any(order => order.Visit == initial.Visit))
                    await store.Import(initial);
            }
            return true;
        }
        finally { gate.Release(); }
    }
}

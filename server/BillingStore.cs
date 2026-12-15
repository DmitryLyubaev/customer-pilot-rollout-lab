using System.Text.RegularExpressions;
using Npgsql;
using static BookingStore;

internal sealed record WorkOrder(string Provider, string Visit, string Depot, string Payer, int Cents,
    string Currency, int Revision, string Mapping, bool Warranty);

internal sealed partial class BillingStore(NpgsqlDataSource source)
{
    internal static bool Identifier(string? value) =>
        value is { Length: > 0 and <= 48 } && Regex.IsMatch(value, @"\A[A-Za-z0-9_-]+\z");

    internal async Task Import(WorkOrder order)
    {
        if (new[] { order.Provider, order.Visit, order.Depot, order.Payer, order.Mapping }.Any(id => !Identifier(id)) ||
            order.Currency != "AUD" || order.Revision < 1 || order.Cents < 0 || (order.Cents == 0) != order.Warranty)
            throw new RolloutConflict("Work order held. Verify stable identity, payer, currency, amount and revision.");

        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockProvider(db, tx, order.Provider);
        var changed = await ScalarAsync(db, tx, default, """
            INSERT INTO billing_work_order(provider,visit,depot,payer,cents,currency,revision,mapping,warranty)
            VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)
            ON CONFLICT(provider,visit) DO UPDATE SET depot=excluded.depot,payer=excluded.payer,
                cents=excluded.cents,currency=excluded.currency,revision=excluded.revision,
                mapping=excluded.mapping,warranty=excluded.warranty
            WHERE billing_work_order.revision < excluded.revision
            RETURNING revision
            """, order.Provider, order.Visit, order.Depot, order.Payer, order.Cents, order.Currency,
            order.Revision, order.Mapping, order.Warranty);
        if (changed == null && await Current(db, tx, order.Provider, order.Visit) != order)
            throw new RolloutConflict("Work order held. The imported revision is older or contradicts the approved order.");
        await tx.CommitAsync();
    }

    private static WorkOrder ReadOrder(NpgsqlDataReader r) =>
        new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4),
            r.GetString(5), r.GetInt32(6), r.GetString(7), r.GetBoolean(8));

    private static async Task<WorkOrder?> Current(NpgsqlConnection db, NpgsqlTransaction tx, string provider, string visit) =>
        (await ReadAsync(db, tx, default, """
            SELECT provider,visit,depot,payer,cents,currency,revision,mapping,warranty
            FROM billing_work_order WHERE provider=$1 AND visit=$2 FOR UPDATE
            """, ReadOrder, provider, visit)).SingleOrDefault();

    internal async Task<List<WorkOrder>> Orders(string provider)
    {
        await using var db = await source.OpenConnectionAsync();
        return await ReadAsync(db, null, default, """
            SELECT provider,visit,depot,payer,cents,currency,revision,mapping,warranty
            FROM billing_work_order WHERE provider=$1 ORDER BY visit
            """, ReadOrder, provider);
    }
}

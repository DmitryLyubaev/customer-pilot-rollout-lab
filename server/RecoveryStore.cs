using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record ComparisonRow(string Reference, string ExpectedPartnerReference, string PortalStatus,
    DateTime? PortalConfirmedAt, int ActiveRevision, string PartnerReference, string PartnerStatus, int SnapshotVersion,
    DateTime ObservedAt, long CallbackCount, long ConfirmationCount, string Discrepancy, string ReviewToken);

internal sealed record ComparisonSnapshot(string AccountId, IReadOnlyList<ComparisonRow> Rows);

internal sealed partial class RecoveryStore(NpgsqlDataSource dataSource)
{
    public async Task<ComparisonSnapshot?> ComparisonAsync(string accountId, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        await ExecuteAsync(db, tx, cancellation, "SET TRANSACTION READ ONLY");
        var rows = await CompareAsync(db, tx, accountId, null, cancellation);
        await tx.CommitAsync(cancellation);
        return new ComparisonSnapshot(accountId, rows);
    }

    private static Task<List<ComparisonRow>> CompareAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        string? reference, CancellationToken cancellation) =>
        ReadAsync(db, tx, cancellation, """
            SELECT b.reference, b.partner_reference, b.status, b.confirmed_at, a.active_revision,
                   s.partner_reference, s.status, s.snapshot_version, s.observed_at,
                   (SELECT count(*) FROM callback_event e WHERE e.account_id = b.account_id
                    AND e.booking_reference = b.reference AND e.partner = 'demo-dispatch'),
                   (SELECT count(*) FROM booking_confirmation c WHERE c.account_id = b.account_id
                    AND c.booking_reference = b.reference)
            FROM partner_snapshot s
            JOIN booking b ON b.account_id = s.account_id AND b.reference = s.booking_reference
            JOIN customer_account a ON a.id = b.account_id
            WHERE b.account_id = $1 AND ($2 IS NULL OR b.reference = $2)
            ORDER BY b.reference
            """, row => MapComparison(row, accountId), accountId, reference);

    private static ComparisonRow MapComparison(NpgsqlDataReader row, string accountId)
    {
        var expected = row.GetString(1);
        var portalStatus = row.GetString(2);
        var partner = row.GetString(5);
        var partnerStatus = row.GetString(6);
        var count = row.GetInt64(9);
        var discrepancy = Classify(expected, portalStatus, partner, partnerStatus, count);
        var result = new ComparisonRow(row.GetString(0), expected, portalStatus, row.IsDBNull(3) ? null : row.GetDateTime(3),
            row.GetInt32(4), partner, partnerStatus, row.GetInt32(7), row.GetDateTime(8), count, row.GetInt64(10),
            discrepancy, "");
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { accountId, result })));
        return result with { ReviewToken = token };
    }

    internal static string Classify(string expected, string portalStatus, string partner, string partnerStatus, long callbackCount)
    {
        if (expected != partner || partnerStatus != "Confirmed") return "Conflict";
        if (portalStatus == "Confirmed") return "AlreadyConfirmed";
        return callbackCount == 0 ? "MissingCallback" : "CallbackPresent";
    }
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

internal sealed record PreviewRow(JobFields Expected, JobFields Actual, List<string> Differences);
internal sealed record DispatchPreview(long DraftId, long CheckId, string Contract, bool Passed, PreviewRow[] Rows, string Evidence);

internal sealed partial class DispatchStore
{
    internal static JobFields Transform(DepotMapping mapping, string reference, DateTime utc) =>
        new(reference, mapping.Depot, mapping.Route,
            TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(mapping.Zone))
                .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));

    public async Task<DispatchPreview> Preview()
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        await ExecuteReadOnly(db, tx);
        return await Preview(db, tx);
    }

    private static Task ExecuteReadOnly(NpgsqlConnection db, NpgsqlTransaction tx) =>
        BookingStore.ExecuteAsync(db, tx, default, "SET TRANSACTION READ ONLY");

    private static async Task<DispatchPreview> Preview(NpgsqlConnection db, NpgsqlTransaction tx)
    {
        var draft = await LatestDraft(db, tx);
        var check = await LatestCheck(db, tx);
        if (draft == null || !check.Passed || check.DraftId != draft.Id)
            throw new RolloutConflict("Run a successful preflight first.");

        // Independent supervisor examples, with both sides of the Sydney daylight saving boundary.
        var december = new DateTime(2026, 12, 8, 3, 0, 0, DateTimeKind.Utc);
        var july = new DateTime(2026, 7, 8, 3, 0, 0, DateTimeKind.Utc);
        PreviewRow Example(DateTime utc, JobFields expected)
        {
            var actual = Transform(draft.Rows.Single(d => d.Depot == expected.Depot), expected.Booking, utc);
            var differences = new List<string>();
            if (expected.Route != actual.Route) differences.Add("route");
            if (expected.Visit != actual.Visit) differences.Add("visit");
            return new PreviewRow(expected, actual, differences);
        }

        PreviewRow[] rows =
        [
            Example(december, new("North summer", "North", "BNE-N", "2026-12-08 13:00")),
            Example(july, new("North winter", "North", "BNE-N", "2026-07-08 13:00")),
            Example(december, new("South summer", "South", "BNE-S", "2026-12-08 13:00")),
            Example(july, new("South winter", "South", "BNE-S", "2026-07-08 13:00"))
        ];
        var fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { draft, check, rows }));
        return new(draft.Id, check.Id, check.Contract, rows.All(row => row.Differences.Count == 0),
            rows, Convert.ToHexString(fingerprint));
    }
}

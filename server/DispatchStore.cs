using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record DepotMapping(string Depot, string Route, string Zone);
internal sealed record Draft(long Id, DepotMapping[] Rows);
internal sealed record DepotFile(string Csv);

internal sealed partial class DispatchStore(NpgsqlDataSource source, IHostApplicationLifetime? lifetime = null)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static (DepotMapping[] Rows, List<string> Errors) Parse(string? csv)
    {
        var errors = new List<string>();
        var depots = new Dictionary<string, DepotMapping>();
        var lines = (csv ?? "").Trim().TrimStart('\uFEFF').Split('\n');
        if (lines[0].Trim() != "depot,route,zone") errors.Add("Line 1 requires depot,route,zone.");
        for (var index = 1; index < lines.Length; index++)
        {
            var line = $"Line {index + 1}";
            var fields = lines[index].Split(',', StringSplitOptions.TrimEntries);
            if (fields.Length != 3)
            {
                errors.Add($"{line} requires three fields.");
                continue;
            }
            var row = new DepotMapping(fields[0], fields[1], fields[2]);
            if (row.Depot is not ("North" or "South")) errors.Add($"{line} needs North or South.");
            else if (!depots.TryAdd(row.Depot, row)) errors.Add($"{line} has a duplicate depot.");
            if (row.Route.Length is < 1 or > 32 || !row.Route.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
                errors.Add($"{line} needs a route using letters, digits or hyphens.");
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(row.Zone, out var zone) || !zone.HasIanaId)
                errors.Add($"{line} needs a valid IANA time zone.");
        }
        if (depots.Count != 2) errors.Add("Include both North and South.");
        return (depots.Values.OrderBy(d => d.Depot).ToArray(), errors);
    }

    public async Task<Draft?> DraftAsync()
    {
        await using var db = await source.OpenConnectionAsync();
        return await LatestDraft(db, null);
    }

    private static async Task<Draft?> LatestDraft(NpgsqlConnection db, NpgsqlTransaction? tx) =>
        (await ReadAsync(db, tx, default, "SELECT id, rows FROM depot_draft ORDER BY id DESC LIMIT 1",
            row => new Draft(row.GetInt64(0), JsonSerializer.Deserialize<DepotMapping[]>(row.GetString(1), Json)!))).SingleOrDefault();

    public async Task<Draft> ImportAsync(DepotMapping[] rows)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockPilot(db, tx);
        var id = (long)(await ScalarAsync(db, tx, default,
            "INSERT INTO depot_draft (rows) VALUES ($1::jsonb) RETURNING id", JsonSerializer.Serialize(rows, Json)))!;
        await tx.CommitAsync();
        return new Draft(id, rows);
    }

    internal static Task<object?> LockPilot(NpgsqlConnection db, NpgsqlTransaction tx) =>
        ScalarAsync(db, tx, default, "SELECT id FROM customer_account WHERE id = 'rivergum' FOR UPDATE");
}

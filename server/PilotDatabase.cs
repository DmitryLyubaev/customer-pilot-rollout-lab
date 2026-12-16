using System.Reflection;
using System.Text.RegularExpressions;
using Npgsql;

internal static class PilotDatabase
{
    private const string DefaultConnection =
        "Host=127.0.0.1;Port=15449;Database=pilot_lab;Username=pilot_lab;Password=local-pilot-demo";

    public static string ConnectionString(string schema, string? connection) =>
        new NpgsqlConnectionStringBuilder(connection ?? DefaultConnection) { SearchPath = ValidateSchema(schema) }
            .ConnectionString;

    public static async Task InitializeAsync(NpgsqlDataSource dataSource, string schema)
    {
        ValidateSchema(schema);
        await using var db = await dataSource.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await using var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1))", db, tx);
        lockCommand.Parameters.Add(new NpgsqlParameter { Value = "pilot-rollout:" + schema });
        await lockCommand.ExecuteNonQueryAsync();

        await using var create = new NpgsqlCommand($"CREATE SCHEMA IF NOT EXISTS \"{schema}\"", db, tx);
        await create.ExecuteNonQueryAsync();
        foreach (var resource in new[]
        {
            "PilotRollout.Schema", "PilotRollout.BookingSchema", "PilotRollout.PartnerSnapshot",
            "PilotRollout.RecoveryApproval", "PilotRollout.RecoveryBatch", "PilotRollout.RecoveryPilot",
            "PilotRollout.Dispatch7",
            "PilotRollout.Dispatch8",
            "PilotRollout.Dispatch10",
            "PilotRollout.Dispatch11",
            "PilotRollout.Dispatch13",
            "PilotRollout.Dispatch14",
            "PilotRollout.Dispatch16",
            "PilotRollout.South17",
            "PilotRollout.South18",
            "PilotRollout.South30",
            "PilotRollout.Billing37",
            "PilotRollout.Billing44",
            "PilotRollout.Billing45",
            "PilotRollout.Billing46",
            "PilotRollout.Billing50",
            "PilotRollout.Billing58",
            "PilotRollout.Engagement61"
        })
        {
            using var script = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!);
            await using var migrate = new NpgsqlCommand(await script.ReadToEndAsync(), db, tx);
            await migrate.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }

    private static string ValidateSchema(string schema) =>
        Regex.IsMatch(schema, @"\A[a-z][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant)
            ? schema
            : throw new InvalidOperationException("PILOT_DB_SCHEMA must be a simple lowercase identifier.");
}

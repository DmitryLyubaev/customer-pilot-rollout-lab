using System.Data;
using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record ActivateRecoveryPilot(long UatRunId);
internal sealed record RecoveryUatCheck(string Name, string Expected, string Actual, bool Passed);
internal sealed record RecoveryUatRun(long Id, bool Passed, DateTime CheckedAt, IReadOnlyList<RecoveryUatCheck> Checks, string SuiteVersion);
internal sealed record RecoveryPilotEvent(string Action, long UatRunId, DateTime RecordedAt);
internal sealed record RecoveryPilot(string AccountId, string State, long? ActiveUatRunId,
    RecoveryUatRun? LatestRun, IReadOnlyList<RecoveryPilotEvent> History);

internal sealed partial class RecoveryStore
{
    private const string RecoveryUatSuite = "missing-callback-recovery-v1";

    public async Task<RecoveryPilot?> PilotAsync(string accountId, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var pilot = await ReadPilotAsync(db, tx, accountId, cancellation);
        await tx.CommitAsync(cancellation);
        return pilot;
    }

    public async Task<RecoveryPilot?> RunUatAsync(string accountId, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        await LockPilotAsync(db, tx, accountId, cancellation);

        // Use stable synthetic inputs and the same classifier as the live comparison.
        RecoveryUatCheck[] checks =
        [
            Check("Missing callback", "MissingCallback", Classify("P-1", "Pending", "P-1", "Confirmed", 0)),
            Check("Existing confirmation", "AlreadyConfirmed", Classify("P-2", "Confirmed", "P-2", "Confirmed", 1)),
            Check("Conflicting partner reference", "Conflict", Classify("P-3", "Pending", "OTHER", "Confirmed", 0)),
            Check("Existing callback", "CallbackPresent", Classify("P-4", "Pending", "P-4", "Confirmed", 1))
        ];
        await ExecuteAsync(db, tx, cancellation, """
            INSERT INTO recovery_uat_run (account_id, suite_version, passed, checks) VALUES ($1, $2, $3, $4::jsonb)
            """, accountId, RecoveryUatSuite, checks.All(check => check.Passed), JsonSerializer.Serialize(checks, WebJson));
        var pilot = await ReadPilotAsync(db, tx, accountId, cancellation);
        await tx.CommitAsync(cancellation);
        return pilot;
    }

    public Task<RecoveryPilot?> ActivatePilotAsync(string accountId, long uatRunId, CancellationToken cancellation = default) =>
        ChangePilotAsync(accountId, uatRunId, cancellation);

    public Task<RecoveryPilot?> PausePilotAsync(string accountId, CancellationToken cancellation = default) =>
        ChangePilotAsync(accountId, null, cancellation);

    private async Task<RecoveryPilot?> ChangePilotAsync(string accountId, long? requestedUat, CancellationToken cancellation)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        await LockPilotAsync(db, tx, accountId, cancellation);
        var current = await ReadPilotAsync(db, tx, accountId, cancellation);
        var next = requestedUat.HasValue ? "Active" : "Paused";
        var uat = requestedUat ?? current.ActiveUatRunId;
        if (requestedUat.HasValue &&
            (current.LatestRun is not { Passed: true, SuiteVersion: RecoveryUatSuite } || current.LatestRun.Id != requestedUat))
            throw new RecoveryConflict("Run recovery UAT and activate with the latest passing result.");
        if (uat is null) throw new RecoveryConflict("Activate the recovery pilot before pausing it.");

        if (current.State != next || current.ActiveUatRunId != uat)
        {
            await ExecuteAsync(db, tx, cancellation, """
                UPDATE recovery_pilot SET state = $1, active_uat_run_id = $2 WHERE account_id = $3
                """, next, uat.Value, accountId);
            await ExecuteAsync(db, tx, cancellation, """
                INSERT INTO recovery_pilot_event (account_id, action, uat_run_id) VALUES ($1, $2, $3)
                """, accountId, next == "Active" ? "Activated" : "Paused", uat.Value);
        }
        var pilot = await ReadPilotAsync(db, tx, accountId, cancellation);
        await tx.CommitAsync(cancellation);
        return pilot;
    }

    private static async Task RequireActivePilotAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        CancellationToken cancellation)
    {
        var state = await ScalarAsync(db, tx, cancellation,
            "SELECT state FROM recovery_pilot WHERE account_id = $1 FOR SHARE", accountId);
        if (state is not "Active")
            throw new RecoveryConflict("New recoveries require an active recovery pilot for this account.");
    }

    private static Task<object?> LockPilotAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        CancellationToken cancellation) => ScalarAsync(db, tx, cancellation,
        "SELECT account_id FROM recovery_pilot WHERE account_id = $1 FOR UPDATE", accountId);

    private static async Task<RecoveryPilot> ReadPilotAsync(NpgsqlConnection db, NpgsqlTransaction tx,
        string accountId, CancellationToken cancellation)
    {
        var state = (await ReadAsync(db, tx, cancellation, """
            SELECT state, active_uat_run_id FROM recovery_pilot WHERE account_id = $1
            """, row => (State: row.GetString(0), Uat: row.IsDBNull(1) ? (long?)null : row.GetInt64(1)), accountId)).Single();
        var latest = (await ReadAsync(db, tx, cancellation, """
            SELECT id, passed, checked_at, checks, suite_version FROM recovery_uat_run
            WHERE account_id = $1 ORDER BY id DESC LIMIT 1
            """, row => new RecoveryUatRun(row.GetInt64(0), row.GetBoolean(1), row.GetDateTime(2),
                JsonSerializer.Deserialize<RecoveryUatCheck[]>(row.GetString(3), WebJson)!, row.GetString(4)), accountId)).SingleOrDefault();
        var history = await ReadAsync(db, tx, cancellation, """
            SELECT action, uat_run_id, recorded_at FROM recovery_pilot_event WHERE account_id = $1 ORDER BY id
            """, row => new RecoveryPilotEvent(row.GetString(0), row.GetInt64(1), row.GetDateTime(2)), accountId);
        return new RecoveryPilot(accountId, state.State, state.Uat, latest, history);
    }

    private static RecoveryUatCheck Check(string name, string expected, string actual) =>
        new(name, expected, actual, expected == actual);
}

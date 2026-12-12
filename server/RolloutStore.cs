using System.Data;
using System.Globalization;
using System.Text.Json;
using Npgsql;

internal sealed record AcceptanceRun(long Id, int RevisionId, string SuiteVersion, bool Passed, AcceptanceResult[] Results,
    DateTime ExecutedAt);
internal sealed record RolloutEvent(long Id, string Action, int FromRevision, int ToRevision, long? AcceptanceRunId,
    DateTime RecordedAt);
internal sealed record RolloutState(Revision Candidate, AcceptanceRun? LatestRun, IReadOnlyList<Account> Accounts,
    IReadOnlyList<RolloutEvent> History, IReadOnlyList<AcceptanceCase> Cases);
internal sealed record CandidateRequest(int CurrentRevisionId, string Basis, string Cutoff);
internal sealed record AcceptanceRequest(int RevisionId);
internal sealed record ActivateRequest(int RevisionId, long AcceptanceRunId);
internal sealed record RollbackRequest(long ActivationId, int ActiveRevisionId);
internal sealed class RolloutConflict(string message) : Exception(message);

internal sealed class RolloutStore(NpgsqlDataSource dataSource)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<RolloutState> StateAsync()
    {
        await using var db = await dataSource.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var revisionId = await CandidateIdAsync(db, tx);
        var revision = await RevisionAsync(db, tx, revisionId);
        var run = await LatestRunAsync(db, tx, revisionId);
        var accounts = await ReadAsync(db, tx, """
            SELECT id, name, time_zone, active_revision FROM customer_account WHERE id IN ('juniper','cedar') ORDER BY id DESC
            """, ReadAccount);
        var history = await ReadAsync(db, tx, """
            SELECT id, action, from_revision, to_revision, acceptance_run_id, recorded_at
            FROM rollout_event WHERE account_id = 'juniper' ORDER BY id DESC
            """, ReadEvent);
        await tx.CommitAsync();
        return new RolloutState(revision, run, accounts, history, BookingRules.Cases);
    }

    public async Task<BookingResult?> EvaluateAsync(BookingRequest request)
    {
        await using var db = await dataSource.OpenConnectionAsync();
        await using var command = Command(db, null, """
            SELECT a.id, a.name, a.time_zone, a.active_revision, r.basis, r.cutoff
            FROM customer_account a JOIN rule_revision r ON r.id = a.active_revision WHERE a.id = $1
            """, request.AccountId);
        await using var row = await command.ExecuteReaderAsync();
        if (!await row.ReadAsync()) return null;
        var account = ReadAccount(row);
        var revision = new Revision(account.ActiveRevision, row.GetString(4),
            row.IsDBNull(5) ? null : row.GetFieldValue<TimeOnly>(5).ToString("HH:mm", CultureInfo.InvariantCulture));
        return BookingRules.Evaluate(account, revision, request.RequestedAt, request.BookingDate);
    }

    public Task<int> SaveCandidateAsync(CandidateRequest request, TimeOnly cutoff) =>
        WithRolloutLockAsync(async (db, tx, current) =>
        {
            EnsureCurrent(current, request.CurrentRevisionId);
            var id = await ScalarAsync<int>(db, tx, """
                INSERT INTO rule_revision (basis, cutoff) VALUES ($1, $2) RETURNING id
                """, request.Basis, cutoff);
            await ExecuteAsync(db, tx, "UPDATE rollout_settings SET candidate_revision = $1", id);
            return id;
        });

    public Task<long> RunAcceptanceAsync(AcceptanceRequest request) =>
        WithRolloutLockAsync(async (db, tx, current) =>
        {
            EnsureCurrent(current, request.RevisionId);
            var candidate = await RevisionAsync(db, tx, current);
            var pilot = await PilotAsync(db, tx);
            var results = BookingRules.Cases.Select(test =>
            {
                var actual = BookingRules.Evaluate(pilot, candidate, test.RequestedAt, test.BookingDate).Eligible;
                return new AcceptanceResult(test.Label, test.ExpectedEligible, actual, actual == test.ExpectedEligible);
            }).ToArray();
            return await ScalarAsync<long>(db, tx, """
                INSERT INTO acceptance_run (account_id, revision_id, suite_version, passed, results)
                VALUES ($1, $2, $3, $4, $5::jsonb) RETURNING id
                """, pilot.Id, current, BookingRules.SuiteVersion, results.All(result => result.Passed),
                JsonSerializer.Serialize(results, Json));
        });

    public Task<long> ActivateAsync(ActivateRequest request) =>
        WithRolloutLockAsync(async (db, tx, current) =>
        {
            EnsureCurrent(current, request.RevisionId);
            var latest = await LatestRunAsync(db, tx, current);
            if (latest is null || latest.Id != request.AcceptanceRunId || !latest.Passed ||
                latest.SuiteVersion != BookingRules.SuiteVersion)
                throw new RolloutConflict("Run passing acceptance on the current candidate before activating.");

            var pilot = await PilotAsync(db, tx);
            if (pilot.ActiveRevision == current)
                throw new RolloutConflict("This revision is already active for Juniper.");

            await ExecuteAsync(db, tx, "UPDATE customer_account SET active_revision = $1 WHERE id = $2", current, pilot.Id);
            return await ScalarAsync<long>(db, tx, """
                INSERT INTO rollout_event (account_id, action, from_revision, to_revision, acceptance_run_id)
                VALUES ($1, 'Activate', $2, $3, $4) RETURNING id
                """, pilot.Id, pilot.ActiveRevision, current, latest.Id);
        });

    public Task<long> RollbackAsync(RollbackRequest request) =>
        WithRolloutLockAsync(async (db, tx, _) =>
        {
            var pilot = await PilotAsync(db, tx);
            var recent = (await ReadAsync(db, tx, """
                SELECT id, action, from_revision, to_revision, acceptance_run_id, recorded_at
                FROM rollout_event WHERE account_id = $1 ORDER BY id DESC LIMIT 1
                """, ReadEvent, pilot.Id)).SingleOrDefault();
            if (recent is null || recent.Action != "Activate" || recent.Id != request.ActivationId ||
                pilot.ActiveRevision != request.ActiveRevisionId || recent.ToRevision != pilot.ActiveRevision)
                throw new RolloutConflict("Refresh the rollout before restoring the previous revision.");

            await ExecuteAsync(db, tx, "UPDATE customer_account SET active_revision = $1 WHERE id = $2",
                recent.FromRevision, pilot.Id);
            return await ScalarAsync<long>(db, tx, """
                INSERT INTO rollout_event (account_id, action, from_revision, to_revision, reverts_event_id)
                VALUES ($1, 'Rollback', $2, $3, $4) RETURNING id
                """, pilot.Id, pilot.ActiveRevision, recent.FromRevision, recent.Id);
        });

    private async Task<T> WithRolloutLockAsync<T>(Func<NpgsqlConnection, NpgsqlTransaction, int, Task<T>> action)
    {
        await using var db = await dataSource.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        // All configuration and rollout mutations acquire this row first.
        var current = await ScalarAsync<int>(db, tx, "SELECT candidate_revision FROM rollout_settings FOR UPDATE");
        var result = await action(db, tx, current);
        await tx.CommitAsync();
        return result;
    }

    private static Task<int> CandidateIdAsync(NpgsqlConnection db, NpgsqlTransaction tx) =>
        ScalarAsync<int>(db, tx, "SELECT candidate_revision FROM rollout_settings");

    private static async Task<Account> PilotAsync(NpgsqlConnection db, NpgsqlTransaction tx) =>
        (await ReadAsync(db, tx, """
            SELECT id, name, time_zone, active_revision FROM customer_account WHERE id = $1
            """, ReadAccount, BookingRules.PilotId)).Single();

    private static async Task<Revision> RevisionAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id) =>
        (await ReadAsync(db, tx, """
            SELECT id, basis, cutoff FROM rule_revision WHERE id = $1
            """, row => new Revision(row.GetInt32(0), row.GetString(1),
                row.IsDBNull(2) ? null : row.GetFieldValue<TimeOnly>(2).ToString("HH:mm", CultureInfo.InvariantCulture)), id)).Single();

    private static async Task<AcceptanceRun?> LatestRunAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id) =>
        (await ReadAsync(db, tx, """
            SELECT id, revision_id, suite_version, passed, results, executed_at
            FROM acceptance_run WHERE account_id = $1 AND revision_id = $2 ORDER BY id DESC LIMIT 1
            """, row => new AcceptanceRun(row.GetInt64(0), row.GetInt32(1), row.GetString(2), row.GetBoolean(3),
                JsonSerializer.Deserialize<AcceptanceResult[]>(row.GetString(4), Json)!, row.GetDateTime(5)),
            BookingRules.PilotId, id)).SingleOrDefault();

    private static Account ReadAccount(NpgsqlDataReader row) =>
        new(row.GetString(0), row.GetString(1), row.GetString(2), row.GetInt32(3));

    private static RolloutEvent ReadEvent(NpgsqlDataReader row) =>
        new(row.GetInt64(0), row.GetString(1), row.GetInt32(2), row.GetInt32(3),
            row.IsDBNull(4) ? null : row.GetInt64(4), row.GetDateTime(5));

    private static void EnsureCurrent(int current, int expected)
    {
        if (current != expected)
            throw new RolloutConflict("The selected revision is no longer the current candidate. Refresh the rollout.");
    }

    private static async Task<List<T>> ReadAsync<T>(NpgsqlConnection db, NpgsqlTransaction tx, string sql,
        Func<NpgsqlDataReader, T> read, params object[] parameters)
    {
        await using var command = Command(db, tx, sql, parameters);
        await using var rows = await command.ExecuteReaderAsync();
        var results = new List<T>();
        while (await rows.ReadAsync()) results.Add(read(rows));
        return results;
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection db, NpgsqlTransaction tx, string sql, params object[] parameters)
    {
        await using var command = Command(db, tx, sql, parameters);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static async Task ExecuteAsync(NpgsqlConnection db, NpgsqlTransaction tx, string sql, params object[] parameters)
    {
        await using var command = Command(db, tx, sql, parameters);
        await command.ExecuteNonQueryAsync();
    }

    private static NpgsqlCommand Command(NpgsqlConnection db, NpgsqlTransaction? tx, string sql, params object[] parameters)
    {
        var command = new NpgsqlCommand(sql, db, tx);
        foreach (var value in parameters) command.Parameters.Add(new NpgsqlParameter { Value = value });
        return command;
    }
}

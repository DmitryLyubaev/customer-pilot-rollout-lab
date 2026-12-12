using System.Data;
using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

internal sealed record PartnerCallback(string AccountId, string BookingReference, string PartnerEventId, string Status);
internal sealed record CallbackReceipt(Guid EventId, bool Duplicate);
internal sealed record ReplayReceipt(Guid EventId, long AttemptId);
internal sealed record BookingSnapshot(string AccountId, string Reference, string Status, DateTime? ConfirmedAt, int ActiveRevision);
internal sealed record MappingRevision(int Revision, bool BookedMappingEnabled, DateTime ChangedAt, string ChangedBy);
internal sealed record CallbackAttempt(long Id, string Kind, string Outcome, string? ErrorCode, DateTime QueuedAt,
    DateTime? CompletedAt, int? MappingRevision, string? TraceId);
internal sealed record CallbackIncident(Guid Id, string PartnerEventId, string PartnerStatus, DateTime ReceivedAt,
    string? TraceId, int DuplicateCount, IReadOnlyList<CallbackAttempt> Attempts);
internal sealed record SupportSnapshot(BookingSnapshot Booking, int MappingRevision, bool BookedMappingEnabled,
    long ConfirmationCount, IReadOnlyList<CallbackIncident> Events, IReadOnlyList<MappingRevision> MappingHistory);
internal sealed class BookingConflict(string message) : Exception(message);
internal sealed class UnknownBooking : Exception;

internal sealed class BookingStore(NpgsqlDataSource dataSource, ILogger<BookingStore> logger)
{
    private const string Partner = "demo-dispatch";
    private readonly Guid workerId = Guid.NewGuid();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<CallbackReceipt> ReceiveAsync(PartnerCallback callback, CancellationToken cancellation = default)
    {
        using var span = BookingTelemetry.Source.StartActivity("pilot.callback.receive");
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        if (await ReadBookingAsync(db, tx, callback.AccountId, callback.BookingReference, cancellation) is null)
            throw new UnknownBooking();

        var id = Guid.NewGuid();
        var payload = JsonSerializer.Serialize(callback, Json);
        var inserted = await ScalarAsync(db, tx, cancellation, """
            INSERT INTO callback_event (id, account_id, booking_reference, partner, partner_event_id, payload, receipt_traceparent)
            VALUES ($1, $2, $3, $4, $5, $6::jsonb, $7)
            ON CONFLICT (account_id, partner, partner_event_id) DO NOTHING RETURNING id
            """, id, callback.AccountId, callback.BookingReference, Partner, callback.PartnerEventId, payload, span?.Id);
        long? attemptId = null;
        if (inserted is null)
        {
            // Update only a semantically identical payload. A conflicting redelivery keeps the original unchanged.
            var original = await ScalarAsync(db, tx, cancellation, """
                UPDATE callback_event SET duplicate_count = duplicate_count + 1
                WHERE account_id = $1 AND partner = $2 AND partner_event_id = $3 AND payload = $4::jsonb
                RETURNING id
                """, callback.AccountId, Partner, callback.PartnerEventId, payload);
            if (original is not Guid originalId)
                throw new BookingConflict("That partner event ID is already associated with a different payload.");
            id = originalId;
        }
        else
        {
            attemptId = await EnqueueAsync(db, tx, id, "Delivery", span?.Id, cancellation);
        }

        await tx.CommitAsync(cancellation);
        BookingTelemetry.Tag(span, callback.AccountId, callback.BookingReference, id, attemptId);
        span?.SetTag("pilot.outcome", inserted is null ? "Duplicate" : "Queued");
        logger.LogInformation("Callback {EventId} for {AccountId}/{BookingReference}, attempt {AttemptId}: {Outcome}",
            id, callback.AccountId, callback.BookingReference, attemptId, inserted is null ? "Duplicate" : "Queued");
        return new CallbackReceipt(id, inserted is null);
    }

    public async Task<BookingSnapshot?> BookingAsync(string accountId, string reference, CancellationToken cancellation = default)
    {
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        return await ReadBookingAsync(db, null, accountId, reference, cancellation);
    }

    public async Task<SupportSnapshot?> SupportAsync(string accountId, string reference, CancellationToken cancellation = default)
    {
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var booking = await ReadBookingAsync(db, tx, accountId, reference, cancellation);
        if (booking is null) return null;

        var mappings = await ReadAsync(db, tx, cancellation, """
            SELECT revision, booked_mapping_enabled, changed_at, changed_by
            FROM partner_mapping_revision WHERE account_id = $1 ORDER BY revision
            """, row => new MappingRevision(row.GetInt32(0), row.GetBoolean(1), row.GetDateTime(2), row.GetString(3)),
            accountId);
        var attempts = await ReadAsync(db, tx, cancellation, """
            SELECT a.event_id, a.id, a.kind, a.outcome, a.error_code, a.queued_at, a.completed_at, a.mapping_revision,
                   a.request_traceparent
            FROM callback_attempt a JOIN callback_event e ON e.id = a.event_id
            WHERE e.account_id = $1 AND e.booking_reference = $2 ORDER BY a.id
            """, row => (
                EventId: row.GetGuid(0),
                Attempt: new CallbackAttempt(row.GetInt64(1), row.GetString(2), row.GetString(3), Text(row, 4),
                    row.GetDateTime(5), row.IsDBNull(6) ? null : row.GetDateTime(6),
                    row.IsDBNull(7) ? null : row.GetInt32(7), BookingTelemetry.TraceId(Text(row, 8)))),
            accountId, reference);
        var byEvent = attempts.ToLookup(item => item.EventId, item => item.Attempt);
        var events = await ReadAsync(db, tx, cancellation, """
            SELECT id, partner_event_id, payload->>'status', received_at, receipt_traceparent, duplicate_count
            FROM callback_event WHERE account_id = $1 AND booking_reference = $2 ORDER BY received_at, id
            """, row => new CallbackIncident(row.GetGuid(0), row.GetString(1), row.GetString(2), row.GetDateTime(3),
                BookingTelemetry.TraceId(Text(row, 4)), row.GetInt32(5), byEvent[row.GetGuid(0)].ToArray()),
            accountId, reference);
        var count = (long)(await ScalarAsync(db, tx, cancellation, """
            SELECT count(*) FROM booking_confirmation WHERE account_id = $1 AND booking_reference = $2
            """, accountId, reference))!;
        await tx.CommitAsync(cancellation);
        return new SupportSnapshot(booking, mappings[^1].Revision, mappings[^1].BookedMappingEnabled, count, events, mappings);
    }

    public async Task<int?> EnableBookedMappingAsync(string accountId, string reference, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        await ScalarAsync(db, tx, cancellation, "SELECT id FROM customer_account WHERE id = $1 FOR UPDATE", accountId);
        if (await ReadBookingAsync(db, tx, accountId, reference, cancellation) is null) return null;

        var revision = await ReadMappingAsync(db, tx, accountId, cancellation);
        if (!revision.Enabled)
        {
            revision = (revision.Revision + 1, true);
            await ExecuteAsync(db, tx, cancellation, """
                INSERT INTO partner_mapping_revision (account_id, revision, booked_mapping_enabled, changed_by)
                VALUES ($1, $2, TRUE, 'local-operator')
                """, accountId, revision.Revision);
        }
        await tx.CommitAsync(cancellation);
        return revision.Revision;
    }

    public async Task<ReplayReceipt?> ReplayAsync(string accountId, string reference, Guid eventId,
        CancellationToken cancellation = default)
    {
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        var original = (await ReadAsync(db, tx, cancellation, """
            SELECT receipt_traceparent FROM callback_event
            WHERE account_id = $1 AND booking_reference = $2 AND id = $3 AND partner = $4
            """, row => Text(row, 0), accountId, reference, eventId, Partner));
        if (original.Count == 0) return null;
        using var span = BookingTelemetry.StartReplay(original[0]);
        var attemptId = await EnqueueAsync(db, tx, eventId, "Replay", span?.Id, cancellation);
        await tx.CommitAsync(cancellation);
        BookingTelemetry.Tag(span, accountId, reference, eventId, attemptId);
        span?.SetTag("pilot.outcome", "Queued");
        logger.LogInformation("Operator queued replay of {EventId} for {AccountId}/{BookingReference}, attempt {AttemptId}",
            eventId, accountId, reference, attemptId);
        return new ReplayReceipt(eventId, attemptId);
    }

    public async Task<bool> ProcessNextAsync(CancellationToken cancellation = default)
    {
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        var work = (await ReadAsync(db, tx, cancellation, """
            SELECT a.id, e.id, e.account_id, e.booking_reference, e.payload->>'status', a.request_traceparent, a.kind,
                   b.id, b.checkpoint_worker_id IS NOT NULL
            FROM callback_attempt a JOIN callback_event e ON e.id = a.event_id
            LEFT JOIN recovery_approval r ON r.attempt_id = a.id
            LEFT JOIN recovery_batch_item i ON i.approval_id = r.id
            LEFT JOIN recovery_batch b ON b.id = i.batch_id
            WHERE a.outcome = 'Queued' AND b.checkpoint_worker_id IS DISTINCT FROM $1
            ORDER BY a.id LIMIT 1 FOR UPDATE OF a SKIP LOCKED
            """, row => new Work(row.GetInt64(0), row.GetGuid(1), row.GetString(2), row.GetString(3),
                row.GetString(4), Text(row, 5), row.GetString(6), row.IsDBNull(7) ? null : row.GetGuid(7),
                row.GetBoolean(8)), workerId)).SingleOrDefault();
        if (work is null) return false;

        using var span = BookingTelemetry.StartProcessing(work.Traceparent);
        BookingTelemetry.Tag(span, work.AccountId, work.Reference, work.EventId, work.AttemptId);
        span?.SetTag("pilot.attempt_kind", work.Kind);
        var mapping = await ReadMappingAsync(db, tx, work.AccountId, cancellation);
        var (outcome, error) = await ApplyAsync(db, tx, work, mapping.Enabled, cancellation);
        await ExecuteAsync(db, tx, cancellation, """
            UPDATE callback_attempt SET outcome = $1, error_code = $2, mapping_revision = $3, completed_at = clock_timestamp()
            WHERE id = $4
            """, outcome, error, mapping.Revision, work.AttemptId);
        if (work.BatchId is Guid batchId)
        {
            var paused = await RecoveryStore.RecordBatchAttemptAsync(db, tx, batchId, work.EventId, workerId, cancellation);
            span?.SetTag("pilot.batch_id", batchId.ToString());
            span?.SetTag("pilot.worker_id", workerId.ToString());
            span?.SetTag("pilot.resumed", work.Resumed);
            span?.SetTag("pilot.checkpoint", paused);
        }
        await tx.CommitAsync(cancellation);

        span?.SetTag("pilot.mapping_revision", mapping.Revision);
        span?.SetTag("pilot.outcome", outcome);
        if (error is not null)
        {
            span?.SetTag("error.type", error);
            span?.SetStatus(ActivityStatusCode.Error, error);
        }
        logger.Log(error is null ? LogLevel.Information : LogLevel.Warning,
            "Processed {EventId} for {AccountId}/{BookingReference}, attempt {AttemptId}, mapping {MappingRevision}: {Outcome} ({ErrorCode})",
            work.EventId, work.AccountId, work.Reference, work.AttemptId, mapping.Revision, outcome, error);
        return true;
    }

    private static async Task<(string Outcome, string? Error)> ApplyAsync(
        NpgsqlConnection db, NpgsqlTransaction tx, Work work, bool bookedEnabled, CancellationToken cancellation)
    {
        // Report the business outcome of a replay even if the mapping is later edited.
        if (await LockBookingAsync(db, tx, work.AccountId, work.Reference, cancellation) is "Confirmed")
            return ("AlreadyApplied", null);

        if (work.Kind == "Recovery" && !await RecoveryStore.ReviewStillMatchesAsync(
                db, tx, work.AccountId, work.Reference, work.EventId, cancellation))
            return ("Failed", "STALE_REVIEW");

        if (work.Status != "CONFIRMED" && !(bookedEnabled && work.Status == "BOOKED"))
            return ("Failed", "UNMAPPED_STATUS");

        if (work.AccountId == "rivergum")
            await DispatchStore.LockPilot(db, tx);
        await ExecuteAsync(db, tx, cancellation, """
            UPDATE booking SET status = 'Confirmed', confirmed_at = clock_timestamp()
            WHERE account_id = $1 AND reference = $2
            """, work.AccountId, work.Reference);
        await ExecuteAsync(db, tx, cancellation, """
            INSERT INTO booking_confirmation (account_id, booking_reference, event_id) VALUES ($1, $2, $3)
            """, work.AccountId, work.Reference, work.EventId);
        if (work.AccountId == "rivergum")
            await DispatchStore.Enqueue(db, tx, work.Reference, cancellation);
        return ("Applied", null);
    }

    internal static Task<object?> LockBookingAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        string reference, CancellationToken cancellation) =>
        ScalarAsync(db, tx, cancellation, "SELECT status FROM booking WHERE account_id = $1 AND reference = $2 FOR UPDATE",
            accountId, reference);

    internal static async Task<long> EnqueueAsync(NpgsqlConnection db, NpgsqlTransaction tx, Guid eventId,
        string kind, string? traceparent, CancellationToken cancellation) =>
        (long)(await ScalarAsync(db, tx, cancellation, """
            INSERT INTO callback_attempt (event_id, kind, request_traceparent) VALUES ($1, $2, $3) RETURNING id
            """, eventId, kind, traceparent))!;

    private static async Task<BookingSnapshot?> ReadBookingAsync(NpgsqlConnection db, NpgsqlTransaction? tx,
        string accountId, string reference, CancellationToken cancellation) =>
        (await ReadAsync(db, tx, cancellation, """
            SELECT b.account_id, b.reference, b.status, b.confirmed_at, a.active_revision
            FROM booking b JOIN customer_account a ON a.id = b.account_id WHERE b.account_id = $1 AND b.reference = $2
            """, row => new BookingSnapshot(row.GetString(0), row.GetString(1), row.GetString(2),
                row.IsDBNull(3) ? null : row.GetDateTime(3), row.GetInt32(4)), accountId, reference)).SingleOrDefault();

    private static async Task<(int Revision, bool Enabled)> ReadMappingAsync(
        NpgsqlConnection db, NpgsqlTransaction tx, string accountId, CancellationToken cancellation) =>
        (await ReadAsync(db, tx, cancellation, """
            SELECT revision, booked_mapping_enabled FROM partner_mapping_revision WHERE account_id = $1
            ORDER BY revision DESC LIMIT 1
            """, row => (row.GetInt32(0), row.GetBoolean(1)), accountId)).Single();

    internal static async Task<List<T>> ReadAsync<T>(NpgsqlConnection db, NpgsqlTransaction? tx, CancellationToken cancellation,
        string sql, Func<NpgsqlDataReader, T> read, params object?[] values)
    {
        await using var command = Command(db, tx, sql, values);
        await using var rows = await command.ExecuteReaderAsync(cancellation);
        var result = new List<T>();
        while (await rows.ReadAsync(cancellation)) result.Add(read(rows));
        return result;
    }

    internal static async Task<object?> ScalarAsync(NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken cancellation,
        string sql, params object?[] values)
    {
        await using var command = Command(db, tx, sql, values);
        return await command.ExecuteScalarAsync(cancellation);
    }

    internal static async Task ExecuteAsync(NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken cancellation,
        string sql, params object?[] values)
    {
        await using var command = Command(db, tx, sql, values);
        await command.ExecuteNonQueryAsync(cancellation);
    }

    private static NpgsqlCommand Command(NpgsqlConnection db, NpgsqlTransaction? tx, string sql, object?[] values)
    {
        var command = new NpgsqlCommand(sql, db, tx);
        foreach (var value in values)
        {
            command.Parameters.Add(value is null
                ? new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = DBNull.Value }
                : new NpgsqlParameter { Value = value });
        }
        return command;
    }

    private static string? Text(NpgsqlDataReader row, int column) => row.IsDBNull(column) ? null : row.GetString(column);

    private sealed record Work(long AttemptId, Guid EventId, string AccountId, string Reference, string Status,
        string? Traceparent, string Kind, Guid? BatchId, bool Resumed);
}

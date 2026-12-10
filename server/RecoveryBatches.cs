using System.Data;
using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using static BookingStore;

internal sealed record ReviewBatch(ApproveRecovery[] Items, bool InterruptAfterFirst);
internal sealed record RecoveryBatch(Guid Id, string AccountId, string Status, string? TraceId, IReadOnlyList<RecoveryBatchItem> Items);
internal sealed record RecoveryBatchItem(string Reference, string Outcome, string? Reason, bool Resumed,
    Guid? EventId, long? AttemptId, string? TraceId);

internal sealed partial class RecoveryStore
{
    public async Task<RecoveryBatch?> CreateBatchAsync(string accountId, ReviewBatch request, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        if (request.Items is not { Length: >= 2 and <= 10 } ||
            request.Items.Any(item => item is null || string.IsNullOrWhiteSpace(item.Reference) || string.IsNullOrWhiteSpace(item.ReviewToken)) ||
            request.Items.Select(item => item.Reference).Distinct(StringComparer.Ordinal).Count() != request.Items.Length)
            throw new RecoveryConflict("Approve between two and ten distinct compared bookings.");

        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        await RequireActivePilotAsync(db, tx, accountId, cancellation);
        var approved = new List<ComparisonRow>();
        foreach (var item in request.Items.OrderBy(item => item.Reference, StringComparer.Ordinal))
        {
            await LockBookingAsync(db, tx, accountId, item.Reference, cancellation);
            var row = await CurrentAsync(db, tx, accountId, item.Reference, cancellation);
            if (row is null || row.ReviewToken != item.ReviewToken) throw new RecoveryConflict(StaleReview);
            approved.Add(row);
        }

        using var span = BookingTelemetry.Source.StartActivity("pilot.recovery.batch");
        var id = Guid.NewGuid();
        span?.SetTag("pilot.batch_id", id.ToString());
        span?.SetTag("pilot.account_id", accountId);
        await ExecuteAsync(db, tx, cancellation, """
            INSERT INTO recovery_batch (id, account_id, traceparent, interrupt_after_first) VALUES ($1, $2, $3, $4)
            """, id, accountId, span?.Id, request.InterruptAfterFirst);
        foreach (var evidence in approved)
            await AddBatchItemAsync(db, tx, accountId, id, evidence, cancellation);

        var batch = await ReadBatchAsync(db, tx, accountId, id, cancellation);
        await tx.CommitAsync(cancellation);
        return batch;
    }

    public async Task<RecoveryBatch?> BatchAsync(string accountId, Guid? id, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var batch = await ReadBatchAsync(db, tx, accountId, id, cancellation);
        await tx.CommitAsync(cancellation);
        return batch;
    }

    private static async Task AddBatchItemAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        Guid batchId, ComparisonRow evidence, CancellationToken cancellation)
    {
        using var span = BookingTelemetry.Source.StartActivity("pilot.recovery.batch.item");
        span?.SetTag("pilot.batch_id", batchId.ToString());
        span?.SetTag("pilot.booking_reference", evidence.Reference);
        var (decision, reason) = evidence.Discrepancy switch
        {
            "MissingCallback" => ("Queued", null),
            "AlreadyConfirmed" => ("Duplicate", "ALREADY_CONFIRMED"),
            "Conflict" => ("Conflict", "PARTNER_CONFLICT"),
            _ => ("CallbackPresent", "CALLBACK_PRESENT")
        };
        span?.SetTag("pilot.outcome", decision);
        if (decision == "Conflict") span?.SetStatus(ActivityStatusCode.Error, reason);

        Guid? approval = null;
        if (decision == "Queued")
        {
            approval = await AddApprovalAsync(db, tx, accountId, evidence, span?.Id, cancellation);
            await QueueApprovedAsync(db, tx, accountId, evidence.Reference, approval.Value, span, cancellation);
        }
        await using var insert = new NpgsqlCommand("""
            INSERT INTO recovery_batch_item (batch_id, account_id, booking_reference, reviewed_snapshot, initial_outcome,
                reason, approval_id, traceparent) VALUES ($1, $2, $3, $4::jsonb, $5, $6, $7, $8)
            """, db, tx);
        foreach (var value in new object[] { batchId, accountId, evidence.Reference, JsonSerializer.Serialize(evidence, WebJson), decision })
            insert.Parameters.Add(new NpgsqlParameter { Value = value });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)reason ?? DBNull.Value });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = (object?)approval ?? DBNull.Value });
        insert.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)span?.Id ?? DBNull.Value });
        await insert.ExecuteNonQueryAsync(cancellation);
    }

    private static async Task<RecoveryBatch?> ReadBatchAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        Guid? id, CancellationToken cancellation)
    {
        var rows = await ReadAsync(db, tx, cancellation, """
            SELECT id, traceparent, checkpoint_worker_id FROM recovery_batch
            WHERE account_id = $1 AND ($2 IS NULL OR id = $2::uuid)
            ORDER BY created_at DESC, id DESC LIMIT 1
            """, row => (Id: row.GetGuid(0), TraceId: BookingTelemetry.TraceId(row.IsDBNull(1) ? null : row.GetString(1)),
                Checkpoint: row.IsDBNull(2) ? (Guid?)null : row.GetGuid(2)), accountId, id?.ToString());
        var batch = rows.SingleOrDefault();
        if (batch.Id == Guid.Empty) return null;
        var items = await ReadAsync(db, tx, cancellation, """
            SELECT i.booking_reference, COALESCE(a.outcome, i.initial_outcome), COALESCE(a.error_code, i.reason),
                   i.processed_worker_id, r.event_id, r.attempt_id, i.traceparent
            FROM recovery_batch_item i
            LEFT JOIN recovery_approval r ON r.id = i.approval_id
            LEFT JOIN callback_attempt a ON a.id = r.attempt_id
            WHERE i.batch_id = $1 ORDER BY i.booking_reference
            """, row => new RecoveryBatchItem(row.GetString(0), row.GetString(1), row.IsDBNull(2) ? null : row.GetString(2),
                batch.Checkpoint.HasValue && !row.IsDBNull(3) && batch.Checkpoint != row.GetGuid(3),
                row.IsDBNull(4) ? null : row.GetGuid(4), row.IsDBNull(5) ? null : row.GetInt64(5),
                BookingTelemetry.TraceId(row.IsDBNull(6) ? null : row.GetString(6))), batch.Id);
        var status = items.Any(item => item.Outcome == "Queued") ? (batch.Checkpoint.HasValue ? "Interrupted" : "Queued")
            : items.Any(item => item.Outcome is "Conflict" or "Failed" or "CallbackPresent") ? "NeedsInvestigation" : "Completed";
        return new RecoveryBatch(batch.Id, accountId, status, batch.TraceId, items);
    }

    internal static async Task<bool> RecordBatchAttemptAsync(NpgsqlConnection db, NpgsqlTransaction tx, Guid batchId,
        Guid eventId, Guid workerId, CancellationToken cancellation)
    {
        await ExecuteAsync(db, tx, cancellation, """
            UPDATE recovery_batch_item i SET processed_worker_id = $1
            FROM recovery_approval r WHERE r.id = i.approval_id AND r.event_id = $2 AND i.batch_id = $3
            """, workerId, eventId, batchId);
        return await ScalarAsync(db, tx, cancellation, """
            UPDATE recovery_batch b SET checkpoint_worker_id = $1
            WHERE id = $2 AND interrupt_after_first AND checkpoint_worker_id IS NULL AND EXISTS (
                SELECT FROM recovery_batch_item i JOIN recovery_approval r ON r.id = i.approval_id
                JOIN callback_attempt a ON a.id = r.attempt_id WHERE i.batch_id = b.id AND a.outcome = 'Queued')
            RETURNING id
            """, workerId, batchId) is Guid;
    }
}

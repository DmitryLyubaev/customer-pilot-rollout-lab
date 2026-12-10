using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record ApproveRecovery(string Reference, string ReviewToken);
internal sealed record RecoveryApproval(Guid Id, string Reference, string Status, Guid? EventId, long? AttemptId,
    string? AttemptOutcome, string? ErrorCode, string? TraceId);
internal sealed class RecoveryConflict(string message) : Exception(message);

internal sealed partial class RecoveryStore
{
    private const string StaleReview = "The booking or partner evidence changed. Compare bookings and review the discrepancy again.";
    private const string SnapshotPartner = "snapshot-recovery";
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<RecoveryApproval?> ApproveAsync(string accountId, ApproveRecovery request, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        await RequireActivePilotAsync(db, tx, accountId, cancellation);
        await LockBookingAsync(db, tx, accountId, request.Reference, cancellation);
        var evidence = await CurrentAsync(db, tx, accountId, request.Reference, cancellation);
        if (!Matches(evidence, request.ReviewToken)) throw new RecoveryConflict(StaleReview);
        using var span = BookingTelemetry.Source.StartActivity("pilot.recovery.approve");
        var id = await AddApprovalAsync(db, tx, accountId, evidence!, span?.Id, cancellation);
        span?.SetTag("pilot.approval_id", id.ToString());
        span?.SetTag("pilot.booking_reference", request.Reference);
        await tx.CommitAsync(cancellation);
        return new RecoveryApproval(id, request.Reference, "Approved", null, null, null, null, BookingTelemetry.TraceId(span?.Id));
    }

    public async Task<RecoveryApproval?> ApprovalAsync(string accountId, Guid id, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        return await ReadApprovalAsync(db, null, accountId, id, cancellation);
    }

    public async Task<RecoveryApproval?> QueueAsync(string accountId, Guid id, CancellationToken cancellation = default)
    {
        if (accountId != BookingRules.PilotId) return null;
        await using var db = await dataSource.OpenConnectionAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        var request = (await ReadAsync(db, tx, cancellation, """
            SELECT booking_reference, review_token, state, approval_traceparent FROM recovery_approval
            WHERE account_id = $1 AND id = $2 FOR UPDATE
            """, row => new ApprovalReview(row.GetString(0), row.GetString(1), row.GetString(2),
                row.IsDBNull(3) ? null : row.GetString(3)), accountId, id)).SingleOrDefault();
        if (request is null) return null;
        if (request.State == "Stale") throw new RecoveryConflict(StaleReview);
        if (request.State == "Approved")
        {
            await RequireActivePilotAsync(db, tx, accountId, cancellation);
            await LockBookingAsync(db, tx, accountId, request.Reference, cancellation);
            var evidence = await CurrentAsync(db, tx, accountId, request.Reference, cancellation);
            if (!Matches(evidence, request.Token))
            {
                await ExecuteAsync(db, tx, cancellation, "UPDATE recovery_approval SET state = 'Stale' WHERE id = $1", id);
                await tx.CommitAsync(cancellation);
                throw new RecoveryConflict(StaleReview);
            }
            using var span = BookingTelemetry.StartLinked("pilot.recovery.queue", request.Traceparent);
            await QueueApprovedAsync(db, tx, accountId, request.Reference, id, span, cancellation);
        }
        var approval = await ReadApprovalAsync(db, tx, accountId, id, cancellation);
        await tx.CommitAsync(cancellation);
        return approval;
    }

    internal static async Task<bool> ReviewStillMatchesAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        string reference, Guid eventId, CancellationToken cancellation)
    {
        var token = await ScalarAsync(db, tx, cancellation, """
            SELECT review_token FROM recovery_approval WHERE event_id = $1 AND account_id = $2 AND booking_reference = $3
            """, eventId, accountId, reference) as string;
        return token is not null && Matches(await CurrentAsync(db, tx, accountId, reference, cancellation), token);
    }

    private static bool Matches(ComparisonRow? row, string token) =>
        row is { Discrepancy: "MissingCallback" } && row.ReviewToken == token;

    private static async Task<ComparisonRow?> CurrentAsync(NpgsqlConnection db, NpgsqlTransaction tx,
        string accountId, string reference, CancellationToken cancellation) =>
        (await CompareAsync(db, tx, accountId, reference, cancellation)).SingleOrDefault();

    private static async Task<Guid> AddApprovalAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        ComparisonRow evidence, string? traceparent, CancellationToken cancellation)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(db, tx, cancellation, """
            INSERT INTO recovery_approval (id, account_id, booking_reference, review_token, reviewed_snapshot, approval_traceparent)
            VALUES ($1, $2, $3, $4, $5::jsonb, $6)
            """, id, accountId, evidence.Reference, evidence.ReviewToken, JsonSerializer.Serialize(evidence, WebJson), traceparent);
        return id;
    }

    private static async Task QueueApprovedAsync(NpgsqlConnection db, NpgsqlTransaction tx, string accountId,
        string reference, Guid approvalId, Activity? span, CancellationToken cancellation)
    {
        var eventId = Guid.NewGuid();
        var partnerEventId = "RECOVERY-" + approvalId.ToString("N");
        var payload = JsonSerializer.Serialize(new PartnerCallback(accountId, reference, partnerEventId, "CONFIRMED"), WebJson);
        await ExecuteAsync(db, tx, cancellation, """
            INSERT INTO callback_event (id, account_id, booking_reference, partner, partner_event_id, payload, receipt_traceparent)
            VALUES ($1, $2, $3, $4, $5, $6::jsonb, $7)
            """, eventId, accountId, reference, SnapshotPartner, partnerEventId, payload, span?.Id);
        var attemptId = await EnqueueAsync(db, tx, eventId, "Recovery", span?.Id, cancellation);
        await ExecuteAsync(db, tx, cancellation, """
            UPDATE recovery_approval SET state = 'Queued', event_id = $1, attempt_id = $2 WHERE id = $3
            """, eventId, attemptId, approvalId);
        BookingTelemetry.Tag(span, accountId, reference, eventId, attemptId);
        span?.SetTag("pilot.approval_id", approvalId.ToString());
    }

    private static async Task<RecoveryApproval?> ReadApprovalAsync(NpgsqlConnection db, NpgsqlTransaction? tx, string accountId,
        Guid id, CancellationToken cancellation) =>
        (await ReadAsync(db, tx, cancellation, """
            SELECT r.id, r.booking_reference, r.state, r.event_id, r.attempt_id, a.outcome, a.error_code,
                   COALESCE(a.request_traceparent, r.approval_traceparent)
            FROM recovery_approval r LEFT JOIN callback_attempt a ON a.id = r.attempt_id
            WHERE r.account_id = $1 AND r.id = $2
            """, row => new RecoveryApproval(row.GetGuid(0), row.GetString(1), row.GetString(2),
                row.IsDBNull(3) ? null : row.GetGuid(3), row.IsDBNull(4) ? null : row.GetInt64(4),
                row.IsDBNull(5) ? null : row.GetString(5), row.IsDBNull(6) ? null : row.GetString(6),
                row.IsDBNull(7) ? null : BookingTelemetry.TraceId(row.GetString(7))), accountId, id)).SingleOrDefault();

    private sealed record ApprovalReview(string Reference, string Token, string State, string? Traceparent);
}

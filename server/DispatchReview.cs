using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record Resolution(string Reference, Guid Evidence, string Reason);
internal sealed record JobReview(Guid Evidence, JobFields Expected, PartnerJob Observed, bool Matches);
internal sealed record DispatchAction(string Reference, string Action, string Actor, string Reason, DateTime RecordedAt);

internal sealed partial class DispatchStore
{
    private static Task Record(NpgsqlConnection db, NpgsqlTransaction tx, string reference, string action,
        string actor, string reason) => ExecuteAsync(db, tx, default, """
            INSERT INTO dispatch_history(reference,action,actor,reason) VALUES ($1,$2,$3,$4)
            """, reference, action, actor, reason);

    public async Task<List<DispatchAction>> History()
    {
        await using var db = await source.OpenConnectionAsync();
        return await ReadAsync(db, null, default, """
            SELECT reference,action,actor,reason,recorded_at FROM dispatch_history ORDER BY id DESC
            """, r => new DispatchAction(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetDateTime(4)));
    }

    // The synthetic partner owns the correction and keeps its original job identity.
    public async Task<LookupRequest> Correct(string reference)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockPilot(db, tx);
        if (reference != "RG-N-103" || await ScalarAsync(db, tx, default, """
            UPDATE partner_job SET payload=jsonb_set(payload,'{route}','"BNE-N"'),version=version+1
            WHERE external_key=$1 AND payload->>'route'='BNE-S'
            AND EXISTS(SELECT FROM dispatch_intent WHERE reference=$2 AND state='Conflict') RETURNING id
            """, ExternalKey(reference),reference) == null)
            throw new RolloutConflict("No incorrect partner route is awaiting correction.");
        await Record(db, tx, reference, "Corrected", "Partner", "Changed the job route to BNE-N.");
        await tx.CommitAsync();
        return new(reference);
    }

    public async Task<JobReview> Review(string reference, DispatcherClient client, Resolution? resolution = null)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockPilot(db, tx);
        var work = (await ReadAsync(db, tx, default, """
            SELECT reference,external_key,payload,send_trace FROM dispatch_intent
            WHERE reference=$1 AND state='Conflict' FOR UPDATE
            """, ReadIntent, reference)).SingleOrDefault();
        if (work == null) throw new RolloutConflict("This case is no longer awaiting a decision.");
        using var span = BookingTelemetry.StartLinked("pilot.dispatch.review", work.Traceparent);
        var book = await client.Book();
        span?.SetTag("pilot.booking_reference", reference);
        var jobs = book?.Where(job => job.Key == work.Key || job.Fields.Booking == reference).ToArray();
        if (jobs is not { Length: 1 }) throw new RolloutConflict("Support needs exactly one verifiable job.");
        var job = jobs.Single();
        var matches = job.Key == work.Key && job.Fields == work.Fields;
        var evidence = resolution?.Evidence ?? Guid.NewGuid();
        var json = JsonSerializer.Serialize(job, Json);
        if (resolution == null)
        {
            await ExecuteAsync(db, tx, default, """
                INSERT INTO dispatch_review(reference,evidence,observed) VALUES ($1,$2,$3::jsonb)
                ON CONFLICT(reference) DO UPDATE SET evidence=EXCLUDED.evidence,observed=EXCLUDED.observed
                """, reference, evidence, json);
            await Record(db, tx, reference, "Inspected", "Support", $"Job {job.Id} revision {job.Version}, route {job.Fields.Route}");
        }
        else
        {
            if (!matches || string.IsNullOrWhiteSpace(resolution.Reason) || await ScalarAsync(db, tx, default, """
                SELECT 1 FROM dispatch_review WHERE reference=$1 AND evidence=$2 AND observed=$3::jsonb
                """, reference,evidence,json) == null)
                throw new RolloutConflict("Refresh the evidence, confirm all fields match and give a reason.");
            await ExecuteAsync(db, tx, default,
                "UPDATE dispatch_intent SET state='Linked',job_id=$2 WHERE reference=$1", reference,job.Id);
            await Record(db, tx, reference, "Linked", "Operator", resolution.Reason.Trim());
        }
        await tx.CommitAsync();
        return new(evidence, work.Fields, job, matches);
    }
}

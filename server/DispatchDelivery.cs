using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record VisitStatus(string Reference, string Depot, string Booking, string State, long? JobId, int Attempts);
internal sealed record Intent(string Reference, string Key, JobFields Fields, string? Traceparent);

internal sealed partial class DispatchStore
{
    internal static string ExternalKey(string reference) => "rivergum-" + reference + "-dispatch";

    internal static async Task Enqueue(NpgsqlConnection db, NpgsqlTransaction tx, string reference, CancellationToken cancellation)
    {
        var scope = (await ReadAsync(db, tx, cancellation, """
            SELECT a.decision_id,v.scheduled_at,d.rows,v.depot
            FROM dispatch_visit v JOIN dispatch_activation a ON a.depot=v.depot AND a.ended_at IS NULL
            JOIN dispatch_decision s ON s.id=a.decision_id JOIN depot_draft d ON d.id=s.draft_id
            WHERE v.reference=$1
            """, r => new { Id = r.GetInt64(0), Time = r.GetDateTime(1), Rows = r.GetString(2), Depot = r.GetString(3) },
            reference)).SingleOrDefault();
        if (scope == null) return;
        var mapping = JsonSerializer.Deserialize<DepotMapping[]>(scope.Rows, Json)!.Single(d => d.Depot == scope.Depot);
        using var confirmation = BookingTelemetry.Source.StartActivity("pilot.dispatch.confirm");
        confirmation?.SetTag("pilot.booking_reference", reference);
        var fields = Transform(mapping, reference, scope.Time);
        await ExecuteAsync(db, tx, cancellation, """
            INSERT INTO dispatch_intent(reference,external_key,decision_id,payload,traceparent,opened_at)
            SELECT $1,$2,$3,$4::jsonb,$5,seconds FROM dispatch_clock
            """, reference, ExternalKey(reference), scope.Id, JsonSerializer.Serialize(fields, Json), Activity.Current?.Id);
    }

    public async Task<List<VisitStatus>> Bookings()
    {
        await using var db = await source.OpenConnectionAsync();
        return await ReadAsync(db, null, default, """
            SELECT v.reference,v.depot,b.status,
                CASE WHEN i.state='Checking' AND NOT pg_try_advisory_xact_lock_shared(
                    hashtextextended(current_schema() || ':' || i.external_key,0)) THEN 'Sending'
                ELSE COALESCE(i.state,CASE WHEN b.status='Pending' THEN 'Pending' ELSE 'Manual' END) END,
                i.job_id,COALESCE(i.attempts,0)
            FROM dispatch_visit v JOIN booking b ON b.account_id='rivergum' AND b.reference=v.reference
            LEFT JOIN dispatch_intent i ON i.reference=v.reference ORDER BY v.reference
            """, r => new VisitStatus(r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),
                r.IsDBNull(4) ? null : r.GetInt64(4),r.GetInt32(5)));
    }

    private static Intent ReadIntent(NpgsqlDataReader row) => new(row.GetString(0),row.GetString(1),
        JsonSerializer.Deserialize<JobFields>(row.GetString(2), Json)!, row.IsDBNull(3) ? null : row.GetString(3));

    private static async Task<Intent?> Claim(NpgsqlConnection db)
    {
        await using var tx = await db.BeginTransactionAsync();
        // Once claimed, a crash must be treated like a lost acknowledgement.
        var work = (await ReadAsync(db, tx, default, """
            UPDATE dispatch_intent SET state='Checking', attempts=attempts+1
            WHERE reference=(SELECT reference FROM dispatch_intent i WHERE state='Queued'
                AND EXISTS(SELECT FROM dispatch_activation a WHERE a.decision_id=i.decision_id AND a.ended_at IS NULL)
                AND NOT (payload->>'depot'='South' AND (SELECT fault FROM partner_fixture)='DelaySouth')
                ORDER BY created_at
                LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING reference,external_key,payload,traceparent
            """, ReadIntent)).SingleOrDefault();
        // Keep the session lock across the commit and HTTP request. PostgreSQL releases it on process loss.
        if (work != null)
            await ExecuteAsync(db, tx, default,
                "SELECT pg_advisory_lock(hashtextextended(current_schema() || ':' || $1,0))", work.Key);
        await tx.CommitAsync();
        return work;
    }

    public async Task<bool> Deliver(DispatcherClient partner)
    {
        await using var session = await source.OpenConnectionAsync();
        var work = await Claim(session);
        if (work == null) return false;
        try
        {
            await Send(work, partner);
            return true;
        }
        finally
        {
            await using var release = new NpgsqlCommand(
                "SELECT pg_advisory_unlock(hashtextextended(current_schema() || ':' || $1,0))", session);
            release.Parameters.AddWithValue(work.Key);
            await release.ExecuteNonQueryAsync();
        }
    }

    private async Task Send(Intent work, DispatcherClient partner)
    {
        using var send = BookingTelemetry.Source.StartActivity("pilot.dispatch.send", ActivityKind.Producer, work.Traceparent);
        send?.SetTag("pilot.booking_reference", work.Reference);
        if (send != null)
        {
            await using var save = source.CreateCommand("UPDATE dispatch_intent SET send_trace=$1 WHERE reference=$2");
            save.Parameters.AddWithValue(send.Id!);
            save.Parameters.AddWithValue(work.Reference);
            await save.ExecuteNonQueryAsync();
        }
        using var response = await partner.SendAsync("jobs/" + work.Key, work.Fields);
        if (response.Headers.Contains("X-Pause-Before-Save")) return;
        if (response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            var job = (await response.Content.ReadFromJsonAsync<PartnerJob>())!;
            await using var db = await source.OpenConnectionAsync();
            await using var tx = await db.BeginTransactionAsync();
            await Match(db, tx, work, job);
            await tx.CommitAsync();
        }
    }

    private static async Task Match(NpgsqlConnection db, NpgsqlTransaction tx, Intent work, PartnerJob job)
    {
        if (job.Key == work.Key && job.Fields == work.Fields)
            await ExecuteAsync(db, tx, default, """
                UPDATE dispatch_intent SET state='Linked',job_id=$2 WHERE reference=$1 AND state='Checking'
                """, work.Reference, job.Id);
        else
            await ExecuteAsync(db, tx, default, """
                UPDATE dispatch_intent SET state='Conflict' WHERE reference=$1 AND state='Checking'
                """, work.Reference);
    }
}

internal sealed class DispatchWorker(DispatchStore store, DispatcherClient client, IHostApplicationLifetime lifetime,
    ILogger<DispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!lifetime.ApplicationStarted.IsCancellationRequested) continue;
            try
            {
                while (!stoppingToken.IsCancellationRequested && await store.Deliver(client)) { }
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException or NpgsqlException or JsonException)
            {
                logger.LogWarning("Dispatch interrupted ({Reason}). Check the job book before retrying.", error.GetType().Name);
            }
        }
    }
}

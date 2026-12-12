using System.Net;
using Npgsql;
using static BookingStore;

internal sealed record LookupRequest(string Reference);

internal sealed partial class DispatchStore
{
    public async Task<LookupRequest> Lookup(string reference, DispatcherClient partner)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockPilot(db, tx);
        var work = (await ReadAsync(db, tx, default, """
            SELECT reference,external_key,payload,COALESCE(send_trace,traceparent) FROM dispatch_intent
            WHERE reference=$1 AND state='Checking' FOR UPDATE
            """, ReadIntent, reference)).SingleOrDefault();
        if (work == null) throw new RolloutConflict("Only a dispatch awaiting acknowledgement can be checked.");
        if (await ScalarAsync(db, tx, default,
            "SELECT pg_try_advisory_xact_lock_shared(hashtextextended(current_schema() || ':' || $1,0))", work.Key) is not true)
            throw new RolloutConflict("The dispatcher is still receiving this visit. Refresh the booking before lookup.");
        using var lookup = BookingTelemetry.StartLinked("pilot.dispatch.lookup", work.Traceparent);
        lookup?.SetTag("pilot.booking_reference", reference);
        try
        {
            using var response = await partner.SendAsync("jobs/" + work.Key);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                await ExecuteAsync(db, tx, default, """
                    UPDATE dispatch_intent i SET state=CASE
                        WHEN NOT EXISTS(SELECT FROM dispatch_activation a WHERE a.decision_id=i.decision_id AND a.ended_at IS NULL)
                            THEN 'Held'
                        WHEN attempts<2 THEN 'Queued' ELSE 'Review' END
                    WHERE reference=$1
                    """, reference);
            }
            else
            {
                var job = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PartnerJob>();
                if (job == null) throw new RolloutConflict("No valid partner response. Check again later.");
                await Match(db, tx, work, job);
                if (job.Key == work.Key && job.Fields == work.Fields)
                {
                    await Record(db, tx, reference, "Linked", "Operator", "Recovered by lookup");
                    using var linked = BookingTelemetry.Source.StartActivity("pilot.dispatch.recovered");
                    linked?.SetTag("pilot.booking_reference", reference);
                    linked?.SetTag("pilot.job_id", job.Id);
                }
            }
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            throw new RolloutConflict("Lookup unavailable. Leave this job pending and check again later.");
        }
        await tx.CommitAsync();
        return new(reference);
    }
}

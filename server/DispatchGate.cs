using System.Data;
using System.Text.Json;
using Npgsql;
using static BookingStore;

internal sealed record DepotRequest(string Depot);
internal sealed record ExpectedVisit(string Reference, JobFields Fields, string? State, long? JobId, string? Review);
internal sealed record ReportRow(string Booking, long? JobId, string Route, string? ObservedRoute, string Outcome,
    string Reason, string Action, string Owner);
internal sealed record Gate(bool Complete, bool Eligible, int Expected, int Matched, int Conflicts,
    int DistinctJobs, int Duplicates, int Exceptions, bool SouthActive, List<ReportRow> Rows);

internal sealed partial class DispatchStore
{
    public async Task<Gate> GateAsync(DispatcherClient client)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await ExecuteReadOnly(db, tx);
        return await Reconcile(db, tx, await client.Book());
    }

    // The activation interval determines membership even if the outbound row has been lost.
    internal static async Task<Gate> Reconcile(NpgsqlConnection db, NpgsqlTransaction tx, PartnerJob[]? book)
    {
        var cohort = await ReadAsync(db, tx, default, """
            SELECT b.reference, v.scheduled_at, d.rows, i.state, i.job_id,
                (SELECT reason FROM dispatch_history h WHERE h.reference=b.reference AND h.action='Linked' LIMIT 1)
            FROM booking b JOIN dispatch_visit v ON v.reference=b.reference
            JOIN dispatch_activation a ON a.depot=v.depot AND b.confirmed_at >= a.started_at
                AND (a.ended_at IS NULL OR b.confirmed_at < a.ended_at)
            JOIN dispatch_decision s ON s.id=a.decision_id JOIN depot_draft d ON d.id=s.draft_id
            LEFT JOIN dispatch_intent i ON i.reference=b.reference
            WHERE b.account_id='rivergum' AND b.status='Confirmed' AND v.depot='North'
            ORDER BY b.reference
            """, r =>
            {
                var map = JsonSerializer.Deserialize<DepotMapping[]>(r.GetString(2), Json)!.Single(d => d.Depot == "North");
                var reference = r.GetString(0);
                return new ExpectedVisit(reference, Transform(map, reference, r.GetDateTime(1)),
                    r.IsDBNull(3) ? null : r.GetString(3), r.IsDBNull(4) ? null : r.GetInt64(4),
                    r.IsDBNull(5) ? null : r.GetString(5));
            });
        var south = await ScalarAsync(db, tx, default,
            "SELECT 1 FROM dispatch_activation WHERE depot='South' AND ended_at IS NULL") != null;
        return CompareBook(cohort, book, south);
    }

    internal static Gate CompareBook(List<ExpectedVisit> cohort, PartnerJob[]? book, bool south)
    {
        var rows = new List<ReportRow>();
        var references = cohort.Select(visit => visit.Reference).ToHashSet();
        var jobs = (book ?? []).Where(job => job.Fields.Depot == "North" || references.Contains(job.Fields.Booking) ||
            job.Key.StartsWith("rivergum-RG-N-", StringComparison.Ordinal)).ToArray();
        var seen = new HashSet<long>();
        foreach (var expected in cohort)
        {
            var key = ExternalKey(expected.Reference);
            var related = jobs.Where(j => j.Key == key || j.Fields.Booking == expected.Reference).ToArray();
            foreach (var candidate in related) seen.Add(candidate.Id);
            var job = related.FirstOrDefault();
            var (outcome, reason, owner) = (book, expected.State, job) switch
            {
                (null, _, _) => ("Incomplete", "Partner read failed", "Support"),
                (_, null, _) => ("Missing", "Missing outbound row", "Support"),
                (_, _, null) => ("Missing", "No partner job", "Support"),
                _ when related.Length > 1 => ("Duplicate", "Multiple jobs for one visit", "Partner"),
                _ when job.Key != key || job.Fields != expected.Fields =>
                    ("Conflict", "Partner key or visit fields differ", "Partner"),
                _ when expected.State != "Linked" || expected.JobId != job.Id =>
                    ("Unresolved", "Job link needs verification", "Support"),
                _ => ("Matched", "", "Supervisor")
            };
            var action = expected.Review ?? (outcome == "Matched" ? "Verified" : "Investigate");
            rows.Add(new(expected.Reference, job?.Id, expected.Fields.Route, job?.Fields.Route, outcome, reason, action, owner));
            foreach (var extra in related.Skip(1))
                rows.Add(new(expected.Reference, extra.Id, expected.Fields.Route, extra.Fields.Route,
                    "Duplicate", "Additional job", "Check assignment", "Partner"));
        }
        foreach (var extra in jobs.Where(job => !seen.Contains(job.Id)))
            rows.Add(new(extra.Fields.Booking, extra.Id, "", extra.Fields.Route, "Unexpected",
                "Outside North pilot cohort", "Check assignment", "Partner"));
        var matches = rows.Count(r => r.Outcome == "Matched");
        var exceptions = rows.Count - matches;
        var duplicates = jobs.Length - jobs.Select(j => j.Fields.Booking).Distinct().Count();
        var sampleReady = new[] { "RG-N-101", "RG-N-102", "RG-N-103" }.All(id => cohort.Any(v => v.Reference == id));
        var distinctJobs = jobs.Select(j => j.Id).Distinct().Count();
        return new(book != null, book != null && sampleReady && exceptions == 0 && distinctJobs == cohort.Count,
            cohort.Count, matches, rows.Count(r => r.Outcome == "Conflict"), distinctJobs, duplicates, exceptions, south, rows);
    }

    public async Task<DepotRequest> Pause(DepotRequest input)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await LockPilot(db, tx);
        var id = await ScalarAsync(db, tx, default, """
            UPDATE dispatch_activation SET ended_at=clock_timestamp()
            WHERE depot=$1 AND ended_at IS NULL RETURNING decision_id
            """, input.Depot);
        if (id == null) throw new RolloutConflict("Select an active depot.");
        await ExecuteAsync(db, tx, default, """
            UPDATE dispatch_intent SET state='Held' WHERE decision_id=$1 AND state='Queued'
            """, id);
        await tx.CommitAsync();
        return input;
    }
}

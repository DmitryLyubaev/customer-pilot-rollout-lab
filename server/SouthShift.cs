using Npgsql;
using System.Security.Cryptography;
using System.Text.Json;
using static BookingStore;

internal sealed record ShiftJob(long JobId, string Reference, FieldEvent? Last);
internal sealed record ShiftBook(bool Complete, List<ShiftJob> Jobs, List<AssignmentReceipt> Receipts);

internal static partial class TechnicianLog
{
    // Enumerate actual dispatches, even when a job has no technician entry.
    private static async Task<IResult> Shift(NpgsqlDataSource source, string drill)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
        if (await ScalarAsync(db,tx,default,"SELECT fault FROM partner_fixture") is "Offline")
            return Results.StatusCode(503);
        var ids = await ReadAsync(db,tx,default,"""
            SELECT id,payload->>'booking' FROM partner_job
            WHERE payload->>'depot'='South' ORDER BY id LIMIT 16
            """, r => (Id:r.GetInt64(0),Reference:r.GetString(1)));
        var jobs = new List<ShiftJob>();
        foreach (var row in ids) jobs.Add(new(row.Id,row.Reference,await Latest(db,tx,row.Id)));
        var receipts = await ReadAsync(db,tx,default,"""
            SELECT result FROM technician_receipt WHERE result->'order'->'review'->>'depot'='South'
            ORDER BY operation_id LIMIT 16
            """, r => JsonSerializer.Deserialize<AssignmentReceipt>(r.GetString(0),DispatchStore.Json)!);
        // Drill responses only. Never change the underlying partner records.
        if (drill == "Swap" && jobs.Count >= 2 && jobs[0].Last is { } a && jobs[1].Last is { } b)
        {
            jobs[0] = jobs[0] with { Last = a with { Technician = b.Technician } };
            jobs[1] = jobs[1] with { Last = b with { Technician = a.Technician } };
        }
        if (drill == "Partial" && jobs.Count > 0) jobs.RemoveAt(jobs.Count-1);
        return Results.Ok(new ShiftBook(drill != "Partial" && ids.Count < 16 && receipts.Count < 16,jobs,receipts));
    }
}

internal sealed record ShiftRow(string Reference, long? JobId, string? Portal, string? Partner,
    Guid? Operation, string? Outcome, string? Issue);
internal sealed record ShiftReport(string Id, long Cutoff, string Mode, string Drill, bool Complete, bool Clear,
    int Expected, int DistinctJobs, int Duplicates, int Exceptions, int Recovered, int Refused, int Applied,
    List<ShiftRow> Rows)
{
    public string Retest => !Clear
        ? "Keep the current technicians. Resolve the listed exceptions and repeat the full comparison."
        : "Refresh the original bookings and check the same job numbers. " +
            string.Join(". ",Rows.Select(r => $"{r.Reference} job {r.JobId} should show {r.Portal}")) +
            ". Stop and contact support if any technician or job differs.";
    private static string Count(int count, string item) => $"{count} {item}{(count == 1 ? "" : "s")}";
    public string Handover => $"South at {Cutoff} simulated seconds, mode {Mode}. " +
        $"{Count(Expected,"eligible visit")}, {Count(DistinctJobs,"job")}, {Count(Duplicates,"duplicate")}, {Count(Exceptions,"exception")}. " +
        $"{Count(Recovered,"history repair")}. {Count(Refused,"change")} refused, {Applied} applied. " +
        (!Complete ? "Incomplete dispatcher evidence. Hold changes." :
         !Clear ? "Hold for review. " + string.Join(" ",Rows.Where(r => r.Issue != null).Select(r => $"{r.Reference} · {r.Issue}.")) :
         Mode == "Pilot" ? "Ask the supervisor to confirm this shift. Do not expand the pilot." :
         "Records agree. Keep the current restriction until the supervisor reviews it.");
}

internal sealed partial class SouthService
{
    internal async Task<ShiftReport> Shift(string drill) => await CompareShift(await Read(),drill);

    private async Task<ShiftReport> CompareShift(SouthState state, string drill)
    {
        if (drill is not ("Healthy" or "Partial" or "Swap") || state.Active == null)
            throw new RolloutConflict("Select a shift for the active South mapping.");
        await using var db = await source.OpenConnectionAsync();
        var visits = await ReadAsync(db,null,default,"""
            SELECT b.reference, i.job_id, i.state FROM booking b JOIN dispatch_visit v ON v.reference=b.reference
            JOIN dispatch_activation a ON a.depot=v.depot AND b.confirmed_at >= a.started_at
                AND (a.ended_at IS NULL OR b.confirmed_at < a.ended_at)
            LEFT JOIN dispatch_intent i ON i.reference=b.reference
            WHERE b.account_id='rivergum' AND b.status='Confirmed' AND v.depot='South' ORDER BY b.reference
            """, r => new { Reference = r.GetString(0), JobId = r.IsDBNull(1) ? (long?)null : r.GetInt64(1),
                Linked = !r.IsDBNull(2) && r.GetString(2) == "Linked" });
        ShiftBook book;
        try { book = await partner.Field<ShiftBook>("field/shift?drill=" + drill); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            book = new(false,[],[]);
        }
        var rows = new List<ShiftRow>();
        foreach (var reference in visits.Select(v => v.Reference).Union(book.Jobs.Select(j => j.Reference))
            .Union(state.Jobs.Select(j => j.Reference)).Union(book.Receipts.Select(r => r.Order.Review.Reference)).Order())
        {
            var visit = visits.FirstOrDefault(v => v.Reference == reference);
            var local = state.Jobs.SingleOrDefault(j => j.Reference == reference);
            var jobs = book.Jobs.Where(j => j.Reference == reference).ToArray();
            var remote = jobs.FirstOrDefault()?.Last;
            var receipts = book.Receipts.Where(r => r.Order.Review.Reference == reference).ToArray();
            var change = local?.Change;
            var issue = visit == null ? "Outside the activation window"
                : local == null || !visit.Linked || local.JobId != visit.JobId ? "Dispatch link missing or changed"
                : jobs.Length > 1 ? "Multiple partner jobs"
                : remote == null ? book.Complete ? "Missing partner record" : "Incomplete partner read"
                : change?.Outcome == "Checking" ? "Look up the original operation"
                : change == null ? receipts.Length > 0 ? "Unexpected partner receipt" : null
                : change.Receipt == null || local.Approval != change.Order.Review.Id || local.Review != change.Order.Review ||
                    change.Receipt.Order != change.Order || receipts.Length != 1 || receipts[0] != change.Receipt
                    ? "Approved operation and receipt disagree" : null;
            if (local != null && remote != null)
            {
                if (remote != local.Current || state.Active.Translate(remote.Code) != local.Status)
                    issue ??= "Technician or field revision differs";
                if (local.Status != "Completed" && state.Seconds-local.VerifiedAt >= 600) issue ??= "Check overdue";
                if (local.Issue != null || local.OpenCase != null || local.RepairThrough != null || local.Conflicts.Count > 0)
                    issue ??= "Review the open case or incomplete history";
            }
            rows.Add(new(reference,visit?.JobId,
                local == null ? null : $"{local.Current.Technician} · {local.Status} r{local.Current.Revision}",
                remote == null ? null : $"{remote.Technician} · {state.Active.Translate(remote.Code) ?? "Unknown"} r{remote.Revision}",
                change?.Order.Id,change?.Outcome,issue));
        }
        var distinct = book.Jobs.Select(j => j.JobId).Distinct().Count();
        var duplicates = book.Jobs.Count - book.Jobs.Select(j => j.Reference).Distinct().Count();
        var exceptions = rows.Count(r => r.Issue != null);
        var clear = book.Complete && exceptions == 0 && visits.Select(v => v.Reference).SequenceEqual(Cohort) &&
            distinct == visits.Count && duplicates == 0;
        var id = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            state.Seconds,state.Mode,epoch = state.Decisions.Count,state.Active.Id,drill,visits,book,rows,
            reviews = state.Jobs.Select(j => new { j.Review,j.Approval,j.VerifiedAt,j.Current,j.Issue })
        },Json)));
        return new(id,state.Seconds,state.Mode,drill,book.Complete,clear,visits.Count,distinct,duplicates,exceptions,
            state.Jobs.Count(j => j.RecoveredHistory),rows.Count(r => r.Outcome == "Refused"),
            rows.Count(r => r.Outcome == "Applied"),rows);
    }
}

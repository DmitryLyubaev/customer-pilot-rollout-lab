using Npgsql;
using System.Text.Json;
using static BookingStore;

internal sealed partial class SouthState
{
    public bool Ready { get; set; }
}

// One three-visit pilot per schema. Lock its local document for short, serial decisions.
// The dispatcher owns a separate transaction and never acquires the portal lock.
internal sealed partial class SouthService(NpgsqlDataSource source, DispatchStore dispatch,
    BookingStore bookings, DispatcherClient partner)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim setup = new(1);

    internal async Task<SouthState> Read()
    {
        await using var command = source.CreateCommand("SELECT document FROM south_pilot");
        var state = await command.ExecuteScalarAsync() is string json
            ? JsonSerializer.Deserialize<SouthState>(json, Json)! : new SouthState();
        state.Seconds = await Now();
        return state;
    }

    private async Task<T> Change<T>(Func<SouthState,Task<T>> run, int advance = 0)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var raw = await ScalarAsync(db, tx, default, "SELECT document FROM south_pilot FOR UPDATE");
        if (raw is not string json) throw new RolloutConflict("Prepare the South scenario first.");
        var state = JsonSerializer.Deserialize<SouthState>(json, Json)!;
        state.Seconds = advance == 0 ? await Now() : (long)(await ScalarAsync(db,tx,default,
            "UPDATE dispatch_clock SET seconds=seconds+$1 RETURNING seconds",advance))!;
        var offsets = state.Jobs.ToDictionary(job => job.JobId,job => job.Timeline.Count);
        var result = await run(state);
        foreach (var job in state.Jobs) job.Observe(state,offsets.GetValueOrDefault(job.JobId));
        await ExecuteAsync(db, tx, default, "UPDATE south_pilot SET document=$1::jsonb",
            JsonSerializer.Serialize(state, Json));
        await tx.CommitAsync();
        return result;
    }

    internal async Task<bool> Prepare()
    {
        await setup.WaitAsync();
        try
        {
            await using (var db = await source.OpenConnectionAsync())
            await using (var tx = await db.BeginTransactionAsync())
            {
                await ExecuteAsync(db,tx,default,"INSERT INTO south_pilot DEFAULT VALUES ON CONFLICT DO NOTHING");
                var ready = await ScalarAsync(db,tx,default,"SELECT document->>'ready' FROM south_pilot");
                await tx.CommitAsync();
                if (ready is "true") return true;
            }
            if (!(await dispatch.Pilot()).Active.Contains("North"))
            {
                var draft = await dispatch.DraftAsync() ?? await dispatch.ImportAsync([
                    new("North","BNE-N","Australia/Brisbane"), new("South","BNE-S","Australia/Brisbane")]);
                await dispatch.Check(draft.Id, partner);
                var preview = await dispatch.Preview();
                var signed = await dispatch.Decide(new("North", preview.Evidence, true, "Rehearsal examples verified"), partner);
                await dispatch.Activate(new("North", signed.Id), partner);
            }
            await Confirm("RG-S-201", "Manual");
            foreach (var id in new[] { "RG-N-101","RG-N-102","RG-N-103" }) await Confirm(id, "Linked");
            if (!(await dispatch.GateAsync(partner)).Eligible) throw new RolloutConflict("Recheck North first.");
            return await Change(s => Task.FromResult(s.Ready = true));
        }
        finally { setup.Release(); }
    }

    internal async Task<VisitStatus> Confirm(string reference, string target)
    {
        if ((await bookings.BookingAsync("rivergum",reference))?.Status == "Pending")
            await bookings.ReceiveAsync(new("rivergum",reference,"visit-" + reference,"CONFIRMED"));
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        for (var i=0; i<120; i++)
        {
            var row = (await dispatch.Bookings()).Single(v => v.Reference == reference);
            if (row.State == target) return row;
            if (reference == "RG-N-102" && row.State == "Checking")
                await dispatch.Lookup(reference, partner);
            if (reference == "RG-N-103" && row.State == "Conflict")
            {
                var evidence = await dispatch.Review(reference, partner);
                if (!evidence.Matches)
                {
                    await dispatch.Correct(reference);
                    evidence = await dispatch.Review(reference, partner);
                }
                await dispatch.Review(reference, partner, new(reference, evidence.Evidence,"Verified North route"));
            }
            await timer.WaitForNextTickAsync();
        }
        throw new RolloutConflict("Check dispatch for " + reference + " before resuming.");
    }

    internal async Task<object> Board()
    {
        var state = await Read();
        var north = state.Ready ? await dispatch.GateAsync(partner) : null;
        var rows = (await dispatch.Bookings()).Where(v => v.Reference == "RG-S-201" || Cohort.Contains(v.Reference));
        return new { enabled = true, state, north, rows };
    }
}

internal static partial class SouthApi
{
    public static void MapSouth(this WebApplication app)
    {
        var lab = app.MapGroup("/api/south");
        Role(lab,"supervisor").MapPost("/quick", (SouthService service) => service.Quick());
        Role(lab,"supervisor").MapPost("/decision", (ShiftDecision input,SouthService service) => service.DecideShift(input));
        Role(lab,"supervisor").MapGet("/shift", (string drill, SouthService service) => service.Shift(drill));
        Role(lab,"operator").MapGet("/case/{reference}/{id:guid}", (string reference, Guid id, SouthService service) =>
            service.Bundle(reference,id));
        Role(lab,"supervisor").MapPost("/resume", (SupervisorReason input, SouthService service) => service.Resume(input));
        Role(lab,"operator").MapPost("/receipt", (ReceiptLookup input, SouthService service) => service.Recover(input));
        Role(lab,"operator").MapPost("/send", (SendChange input, SouthService service) => service.Send(input));
        Role(lab,"operator").MapPost("/propose", (ChangeRequest input, SouthService service) => service.Propose(input));
        Role(lab,"supervisor").MapPost("/approve", (Proposal input, SouthService service) => service.Approve(input));
        Role(lab,"operator").MapGet("/support/{reference}", (string reference, SouthService service) => service.Evidence(reference));
        Role(lab,"operator").MapPost("/claim", (CaseAction input, SouthService service, HttpContext ctx) =>
            service.Claim(input,ctx.Request.Headers["X-Pilot-Actor"].ToString()));
        Role(lab,"operator").MapPost("/note", (CaseAction input, SouthService service, HttpContext ctx) =>
            service.Note(input,ctx.Request.Headers["X-Pilot-Actor"].ToString()));
        Role(lab,"operator").MapPost("/repair", (HistoryRequest input, SouthService service) => service.Repair(input));
        Role(lab,"operator").MapPost("/check", (Sweep input, SouthService service) => service.Check(input));
        Role(lab,"operator").MapPost("/replay", (LookupRequest input, SouthService service) => service.Replay(input.Reference));
        Role(lab,"partner").MapPost("/move", (Movement input, SouthService service) => service.Move(input));
        Role(lab,"partner").MapPost("/notify", async (FieldEvent input, SouthService service) =>
        {
            var result = await service.Notify(input);
            return result == "Conflict" ? Results.Conflict(new { error = "Event conflict retained for review." })
                : Results.Accepted(value: new { result });
        });
        Role(lab,"operator").MapPost("/launch", (SouthService service) => service.Launch());
        Role(lab,"supervisor").MapPost("/accept", (FieldAcceptance input, SouthService service) => service.Accept(input));
        Role(lab,"operator").MapPost("/enable", (FieldActivation input, SouthService service) => service.Enable(input.MapId));
        Role(lab,"operator").MapPost("/preview", (MapInput input, SouthService service) => service.PreviewMap(input.Name));
        lab.MapGet("", (SouthService service) => service.Board());
        Role(lab, "supervisor").MapPost("/prepare", (SouthService service) => service.Prepare());
    }

    private static RouteGroupBuilder Role(RouteGroupBuilder lab, string role)
    {
        var group = lab.MapGroup("");
        group.AddEndpointFilter((context, next) =>
            context.HttpContext.Request.Headers["X-Pilot-Role"] == role
                ? next(context) : ValueTask.FromResult<object?>(Results.StatusCode(403)));
        return group;
    }
}

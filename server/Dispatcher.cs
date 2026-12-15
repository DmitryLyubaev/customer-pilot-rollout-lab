using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Npgsql;
using static BookingStore;

internal sealed record JobFields(string Booking, string Depot, string Route, string Visit);
internal sealed record PartnerJob(long Id, string Key, JobFields Fields, int Version);
internal sealed record Capability(string Contract, bool Lookup, int Generation, bool CanDeliver);
internal sealed record FixtureRequest(string Fault);
internal sealed record DraftRequest(long DraftId);
internal sealed record Preflight(long Id, long DraftId, string Contract, bool Passed, string Action);

// Use the bound loopback port, including ephemeral test ports. Never trust a request Host header.
internal sealed class DispatcherClient(IServer server) : IDisposable
{
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(4) };
    internal readonly string Marker = Guid.NewGuid().ToString("N");

    public Task<HttpResponseMessage> SendAsync(string path, JobFields? job = null) => Send(path, job);

    private async Task<HttpResponseMessage> Send(string path, object? job)
    {
        var origin = server.Features.Get<IServerAddressesFeature>()!.Addresses.Select(value => new Uri(value))
            .First(value => value.IsLoopback);
        using var request = new HttpRequestMessage(job == null ? HttpMethod.Get : HttpMethod.Post,
            new Uri(origin, "/api/rivergum/dispatcher/" + path));
        request.Headers.Add("X-Local-Simulator", Marker);
        if (job != null) request.Content = JsonContent.Create(job);
        return await http.SendAsync(request);
    }

    public async Task<T> Field<T>(string path, object? body = null)
    {
        using var response = await Send(path, body);
        if (response.StatusCode == System.Net.HttpStatusCode.Conflict)
            throw new RolloutConflict("The dispatcher rejected that transition.");
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<T>())!;
    }

    public async Task<Capability> Capabilities()
    {
        using var response = await SendAsync("capabilities");
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Capability>())!;
    }

    public async Task<PartnerJob[]?> Book()
    {
        try
        {
            using var response = await SendAsync("book");
            return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<PartnerJob[]>() : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public void Dispose() => http.Dispose();
}

internal static partial class DispatchEndpoints
{
    private static bool Persona(HttpContext context, string role) =>
        context.Request.Headers["X-Pilot-Role"] == role;

    private static void MapDispatcher(RouteGroupBuilder lab)
    {
        var partner = lab.MapGroup("/dispatcher");
        partner.AddEndpointFilter((context, next) =>
            context.HttpContext.Request.Headers["X-Local-Simulator"] ==
                context.HttpContext.RequestServices.GetRequiredService<DispatcherClient>().Marker
                ? next(context) : ValueTask.FromResult<object?>(Results.StatusCode(403)));
        TechnicianLog.Map(partner);
        partner.MapGet("/book", async (NpgsqlDataSource source) =>
        {
            await using var db = await source.OpenConnectionAsync();
            await using var tx = await db.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
            if (await ScalarAsync(db, tx, default, "SELECT fault FROM partner_fixture") is "Offline")
                return Results.StatusCode(503);
            return Results.Ok(await ReadAsync(db, tx, default,
                "SELECT id,external_key,payload,version FROM partner_job ORDER BY id", PartnerBook.Read));
        });
        lab.MapGet("/book", async (DispatcherClient partner) => new { jobs = await partner.Book() });
        partner.MapGet("/capabilities", async (NpgsqlDataSource source) =>
        {
            await using var db = await source.OpenConnectionAsync();
            return (await ReadAsync(db, null, default, "SELECT fault, generation FROM partner_fixture",
                r => new Capability(r.GetString(0) == "Incompatible" ? "dispatch-2" : "dispatch-1",
                    r.GetString(0) is not ("NoLookup" or "Offline"), r.GetInt32(1),
                    r.GetString(0) is not ("Absent" or "StopBeforeSave" or "DelaySouth" or "Offline")))).Single();
        });
        partner.MapGet("/routes/{route}", async (string route, NpgsqlDataSource source) =>
        {
            await using var db = await source.OpenConnectionAsync();
            await using var command = new NpgsqlCommand("SELECT fault FROM partner_fixture", db);
            var missing = await command.ExecuteScalarAsync() is "MissingRoute" && route == "BNE-N";
            return !missing && route is "BNE-N" or "BNE-S" ? Results.Ok() : Results.NotFound();
        });
        partner.MapPost("/jobs/{key}", (string key, JobFields fields, NpgsqlDataSource source, HttpContext context) =>
            PartnerBook.Create(key, fields, source, context));
        partner.MapGet("/jobs/{key}", (string key, NpgsqlDataSource source) => PartnerBook.Lookup(key, source));
        lab.MapPost("/fixture", async (FixtureRequest input, HttpContext context, NpgsqlDataSource source) =>
        {
            if (!Persona(context, "partner")) return Results.StatusCode(403);
            if (input.Fault is not ("Ready" or "Incompatible" or "NoLookup" or "MissingRoute" or "Offline" or "StopBeforeSave" or "Absent" or "DelaySouth"))
                return Results.BadRequest();
            await using var db = await source.OpenConnectionAsync();
            await using var tx = await db.BeginTransactionAsync();
            await DispatchStore.LockPilot(db, tx);
            await ExecuteAsync(db, tx, default, """
                UPDATE partner_fixture SET fault = $1, generation = generation + 1 WHERE fault <> $1
                """, input.Fault);
            await tx.CommitAsync();
            return Results.Ok(input);
        });
        lab.MapGet("/counts", async (NpgsqlDataSource source) =>
        {
            await using var db = await source.OpenConnectionAsync();
            return (await ReadAsync(db, null, default, """
                SELECT count(*) FILTER (WHERE operation='create'), count(*) FILTER (WHERE operation='lookup'),
                    (SELECT count(*) FROM partner_job) FROM partner_request
                """, r => new { creates = r.GetInt64(0), lookups = r.GetInt64(1), jobs = r.GetInt64(2) })).Single();
        });
    }
}

internal static class PartnerBook
{
    internal static PartnerJob Read(NpgsqlDataReader r) => new(r.GetInt64(0), r.GetString(1),
        System.Text.Json.JsonSerializer.Deserialize<JobFields>(r.GetString(2), DispatchStore.Json)!, r.GetInt32(3));

    internal static async Task<IResult> Create(string key, JobFields fields, NpgsqlDataSource source, HttpContext context)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await ExecuteAsync(db, tx, default, "INSERT INTO partner_request VALUES ($1, 'create')", key);
        var fault = await ScalarAsync(db, tx, default, "SELECT fault FROM partner_fixture");
        if (fault is "Absent")
        {
            await tx.CommitAsync();
            return Results.StatusCode(503);
        }
        var recorded = fields.Booking == "RG-N-103" ? fields with { Route = "BNE-S" } : fields;
        var json = System.Text.Json.JsonSerializer.Serialize(recorded, DispatchStore.Json);
        var inserted = await ScalarAsync(db, tx, default, """
            INSERT INTO partner_job(external_key,payload,original_request)
            VALUES ($1,$2::jsonb,$3::jsonb) ON CONFLICT DO NOTHING RETURNING id
            """, key, json, System.Text.Json.JsonSerializer.Serialize(fields, DispatchStore.Json));
        if (inserted is long id && fields.Depot == "South" &&
            (fields.Booking is "RG-S-202" or "RG-S-203" or "RG-S-204" || BillingProfiles.IsFixtureReference(fields.Booking)))
            await TechnicianLog.Assign(db, tx, id, fields.Booking);
        var identical = await ScalarAsync(db, tx, default,
            "SELECT original_request=$2::jsonb FROM partner_job WHERE external_key=$1", key,
            System.Text.Json.JsonSerializer.Serialize(fields, DispatchStore.Json));
        var job = (await ReadAsync(db, tx, default,
            "SELECT id,external_key,payload,version FROM partner_job WHERE external_key=$1", Read, key)).Single();
        await tx.CommitAsync();
        if (inserted != null && fields.Booking == "RG-N-102" && job.Fields == fields)
        {
            context.Abort();
            return Results.Empty;
        }
        if (fault is "StopBeforeSave") context.Response.Headers["X-Pause-Before-Save"] = "1";
        return identical is true ? Results.Ok(job) : Results.Conflict(job);
    }

    internal static async Task<IResult> Lookup(string key, NpgsqlDataSource source)
    {
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await ExecuteAsync(db, tx, default, "INSERT INTO partner_request VALUES ($1, 'lookup')", key);
        if (await ScalarAsync(db, tx, default, "SELECT fault FROM partner_fixture") is "Offline" or "NoLookup")
        {
            await tx.CommitAsync();
            return Results.StatusCode(503);
        }
        var job = (await ReadAsync(db, tx, default,
            "SELECT id,external_key,payload,version FROM partner_job WHERE external_key=$1", Read, key)).SingleOrDefault();
        await tx.CommitAsync();
        return job == null ? Results.NotFound() : Results.Ok(job);
    }
}

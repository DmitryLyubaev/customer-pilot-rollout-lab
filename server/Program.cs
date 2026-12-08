using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Npgsql;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    WebRootPath = Path.Combine(Directory.GetCurrentDirectory(), "web", "dist")
});
var schema = Environment.GetEnvironmentVariable("PILOT_DB_SCHEMA") ?? "pilot";
if (!Regex.IsMatch(schema, @"\A[a-z][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant))
    throw new InvalidOperationException("PILOT_DB_SCHEMA must be a simple lowercase identifier.");

var connectionString = new NpgsqlConnectionStringBuilder(
    Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION") ??
    "Host=127.0.0.1;Port=15449;Database=pilot_lab;Username=pilot_lab;Password=local-pilot-demo")
{
    SearchPath = schema
};
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString.ConnectionString));
builder.Services.AddSingleton<RolloutStore>();

var app = builder.Build();
await InitializeAsync(app.Services.GetRequiredService<NpgsqlDataSource>(), schema);
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (RolloutConflict error)
    {
        context.Response.StatusCode = StatusCodes.Status409Conflict;
        await context.Response.WriteAsJsonAsync(new { error = error.Message });
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapPost("/api/booking-eligibility", async (BookingRequest request, RolloutStore store) =>
{
    if (string.IsNullOrEmpty(request.AccountId) || request.BookingDate == default || request.RequestedAt == default)
        return Results.BadRequest(new { error = "Provide an account, a request timestamp and a booking date." });
    var result = await store.EvaluateAsync(request);
    return result is null ? Results.NotFound(new { error = "Unknown demo account." }) : Results.Ok(result);
});

var rollout = app.MapGroup("/api/rollout");
rollout.MapGet("/", async (RolloutStore store) => Results.Ok(await store.StateAsync()));
rollout.MapPost("/candidate", async (CandidateRequest request, RolloutStore store) =>
{
    if (request.Basis is not ("Local" or "UTC") ||
        !TimeOnly.TryParseExact(request.Cutoff, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cutoff))
        return Results.BadRequest(new { error = "Choose a time basis and use a cutoff in HH:mm format." });
    return Results.Ok(new { revisionId = await store.SaveCandidateAsync(request, cutoff) });
});
rollout.MapPost("/uat", async (AcceptanceRequest request, RolloutStore store) =>
    Results.Ok(new { runId = await store.RunAcceptanceAsync(request) }));
rollout.MapPost("/activate", async (ActivateRequest request, RolloutStore store) =>
    Results.Ok(new { eventId = await store.ActivateAsync(request) }));
rollout.MapPost("/rollback", async (RollbackRequest request, RolloutStore store) =>
    Results.Ok(new { eventId = await store.RollbackAsync(request) }));

app.Run();

static async Task InitializeAsync(NpgsqlDataSource dataSource, string schema)
{
    await using var db = await dataSource.OpenConnectionAsync();
    await using var tx = await db.BeginTransactionAsync();
    await using var lockCommand = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1))", db, tx);
    lockCommand.Parameters.Add(new NpgsqlParameter { Value = "pilot-rollout:" + schema });
    await lockCommand.ExecuteNonQueryAsync();

    // The configured identifier has already passed the restrictive validation above.
    await using var create = new NpgsqlCommand($"CREATE SCHEMA IF NOT EXISTS \"{schema}\"", db, tx);
    await create.ExecuteNonQueryAsync();
    using var script = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("PilotRollout.Schema")!);
    await using var migrate = new NpgsqlCommand(await script.ReadToEndAsync(), db, tx);
    await migrate.ExecuteNonQueryAsync();
    await tx.CommitAsync();
}

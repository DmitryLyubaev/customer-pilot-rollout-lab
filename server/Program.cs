using System.Globalization;
using Npgsql;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    WebRootPath = Path.GetFullPath("../../../../web/dist", AppContext.BaseDirectory)
});
var schema = Environment.GetEnvironmentVariable("PILOT_DB_SCHEMA") ?? "pilot";
var connectionString = PilotDatabase.ConnectionString(schema, Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION"));
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<RolloutStore>();
builder.Services.AddSingleton<BookingStore>();
builder.Services.AddSingleton<RecoveryStore>();
builder.Services.AddSingleton<DispatchStore>();
builder.Services.AddSingleton<DispatcherClient>();
builder.Services.AddSingleton<SouthService>();
var reviewEnabled = Environment.GetEnvironmentVariable("PILOT_ENGAGEMENT") == "1" && schema != "pilot";
var enterpriseEnabled = Environment.GetEnvironmentVariable("PILOT_ENTERPRISE") == "1" && schema != "pilot";
if (reviewEnabled || enterpriseEnabled) builder.Services.AddSingleton<EngagementStore>();
if (enterpriseEnabled) builder.Services.AddSingleton<EnterpriseStore>();
var billingEnabled = Environment.GetEnvironmentVariable("PILOT_BILLING") == "1" && schema != "pilot";
if (billingEnabled)
{
    builder.Services.AddSingleton(_ => new BillingPartner(new Uri("http://127.0.0.1:15890"), schema));
    builder.Services.AddSingleton<BillingStore>();
    builder.Services.AddSingleton<BillingFixture>();
    builder.Services.AddSingleton<BillingCompletion>();
    builder.Services.AddSingleton<BillingDesk>();
    builder.Services.AddSingleton<BillingBatchStore>();
}
builder.Services.AddHostedService<BookingWorker>();
builder.Services.AddHostedService<DispatchWorker>();

const string serviceName = "customer-pilot-rollout-lab";
var exportTelemetry = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
var exportMetrics = enterpriseEnabled && int.TryParse(builder.Configuration["PILOT_METRICS_PORT"], out var port) && port is >= 1024 and <= 65535;
if (exportMetrics) builder.Services.AddHostedService<EnterpriseMetrics>();
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(serviceName))
    .WithTracing(tracing =>
    {
        tracing.AddSource(BookingTelemetry.SourceName)
            .AddAspNetCoreInstrumentation(options => options.Filter = context =>
                context.Request.Path.StartsWithSegments("/api/partner") ||
                context.Request.Path.StartsWithSegments("/api/support") ||
                context.Request.Path.StartsWithSegments("/api/south") ||
                context.Request.Path.StartsWithSegments("/api/billing") ||
                context.Request.Path.StartsWithSegments("/review-gateway") ||
                context.Request.Path.StartsWithSegments("/api/engagements") ||
                context.Request.Path.StartsWithSegments("/api/rivergum") ||
                context.Request.Path.StartsWithSegments("/api/recovery"));
        if (exportTelemetry) tracing.AddOtlpExporter(options => options.Protocol = OtlpExportProtocol.HttpProtobuf);
    })
    .WithMetrics(metrics =>
    {
        if (!exportMetrics) return;
        metrics.AddMeter(EnterpriseMetrics.MeterName).AddOtlpExporter(options =>
        {
            options.Protocol = OtlpExportProtocol.HttpProtobuf;
            options.Endpoint = new Uri($"http://127.0.0.1:{builder.Configuration["PILOT_METRICS_PORT"]}/api/v1/otlp/v1/metrics");
        });
    });
if (exportTelemetry)
{
    builder.Logging.AddOpenTelemetry(options =>
    {
        options.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(serviceName));
        options.AddOtlpExporter(exporter => exporter.Protocol = OtlpExportProtocol.HttpProtobuf);
    });
}

var app = builder.Build();
await PilotDatabase.InitializeAsync(app.Services.GetRequiredService<NpgsqlDataSource>(), schema);
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (EngagementError error)
    {
        context.Response.StatusCode = error.Status;
        await context.Response.WriteAsJsonAsync(new { code = error.Code, error = error.Message, releaseBlocked = true });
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

app.MapGet("/api/version", () => new { version = ProductRelease.Version });

app.MapBookingIncident();
app.MapRecovery();
app.MapDispatch();
if (Environment.GetEnvironmentVariable("PILOT_SOUTH") == "1" && schema != "pilot")
    app.MapSouth();
else
    app.MapGet("/api/south", () => new { enabled = false });

if (billingEnabled) app.MapBilling();
else app.MapGet("/api/billing", () => new { enabled = false });

if (reviewEnabled || enterpriseEnabled)
{
    app.MapEngagements();
    app.MapReviewGateway(Environment.GetEnvironmentVariable("PILOT_REVIEW_WORKER"));
}

if (enterpriseEnabled) app.MapEnterprise();

app.Run();

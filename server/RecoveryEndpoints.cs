internal static partial class RecoveryEndpoints
{
    public static void MapRecovery(this WebApplication app)
    {
        var recovery = app.MapGroup("/api/recovery/{accountId}");
        recovery.MapGet("/comparison", async (string accountId, RecoveryStore store, CancellationToken cancellation) =>
        {
            var comparison = await store.ComparisonAsync(accountId, cancellation);
            return comparison is null ? Unavailable() : Results.Ok(comparison);
        });
        recovery.MapGet("/approvals/{id:guid}", async (string accountId, Guid id, RecoveryStore store, CancellationToken cancellation) =>
            Result(await store.ApprovalAsync(accountId, id, cancellation)));
        recovery.MapGet("/batches/latest", async (string accountId, RecoveryStore store, CancellationToken cancellation) =>
            Result(await store.BatchAsync(accountId, null, cancellation)));
        recovery.MapGet("/batches/{id:guid}", async (string accountId, Guid id, RecoveryStore store, CancellationToken cancellation) =>
            Result(await store.BatchAsync(accountId, id, cancellation)));
        recovery.MapGet("/pilot", async (string accountId, RecoveryStore store, CancellationToken cancellation) =>
            Result(await store.PilotAsync(accountId, cancellation)));

        var operations = recovery.MapGroup("");
        operations.AddEndpointFilter(BookingEndpoints.OperatorOnly);
        operations.AddEndpointFilter(TranslateRecoveryConflict);
        operations.MapPost("/approvals", async (string accountId, ApproveRecovery request, RecoveryStore store,
            CancellationToken cancellation) =>
        {
            if (string.IsNullOrWhiteSpace(request.Reference) || string.IsNullOrWhiteSpace(request.ReviewToken))
                return Results.BadRequest(new { error = "Provide the booking reference and comparison review token." });
            return Result(await store.ApproveAsync(accountId, request, cancellation));
        });
        operations.MapPost("/approvals/{id:guid}/apply", async (string accountId, Guid id, RecoveryStore store,
            CancellationToken cancellation) => Result(await store.QueueAsync(accountId, id, cancellation)));
        operations.MapPost("/batches", async (string accountId, ReviewBatch request, RecoveryStore store,
            CancellationToken cancellation) => Result(await store.CreateBatchAsync(accountId, request, cancellation)));
        operations.MapPost("/pilot/uat", async (string accountId, RecoveryStore store, CancellationToken cancellation) =>
            Result(await store.RunUatAsync(accountId, cancellation)));
        operations.MapPost("/pilot/activate", async (string accountId, ActivateRecoveryPilot request, RecoveryStore store,
            CancellationToken cancellation) => Result(await store.ActivatePilotAsync(accountId, request.UatRunId, cancellation)));
        operations.MapPost("/pilot/pause", async (string accountId, RecoveryStore store, CancellationToken cancellation) =>
            Result(await store.PausePilotAsync(accountId, cancellation)));
    }

    private static async ValueTask<object?> TranslateRecoveryConflict(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try { return await next(context); }
        catch (RecoveryConflict error) { return Results.Conflict(new { error = error.Message }); }
    }

    private static IResult Result<T>(T? value) where T : class => value is null ? Unavailable() : Results.Ok(value);

    private static IResult Unavailable() => Results.NotFound(new { error = "No matching recovery record for this account." });
}

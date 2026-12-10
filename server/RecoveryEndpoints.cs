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
    }

    private static IResult Unavailable() => Results.NotFound(new { error = "Recovery comparison is available for Juniper." });
}

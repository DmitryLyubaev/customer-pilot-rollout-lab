internal static partial class EnterpriseApi
{
    internal static void MapEnterprise(this WebApplication app)
    {
        var api = app.MapGroup("/api/enterprise");
        api.MapGet("/{unit}", async (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context);
            var state = await store.Read(unit);
            return new { unit, state.Mode, state.Discovery };
        });
        api.MapPost("/{unit}/discovery", (string unit, DiscoveryResolution input, EnterpriseStore store, HttpContext context) =>
            store.Resolve(unit, Actor(unit, context, "partner").Id, input));
    }

    private static EngagementActor Actor(string unit, HttpContext context, string? role = null)
    {
        EnterpriseStore.RequireUnit(unit);
        return EngagementActor.InTeam(unit, context.Request.Headers["X-Review-Actor"].ToString(), role);
    }
}

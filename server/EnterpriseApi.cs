internal static partial class EnterpriseApi
{
    internal static void MapEnterprise(this WebApplication app)
    {
        var api = app.MapGroup("/api/enterprise");
        api.MapGet("/{unit}", async (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context);
            var state = await store.Read(unit);
            return new { unit, state.Mode, state.Discovery, state.Policy, state.Mapping };
        });
        api.MapPost("/{unit}/discovery", (string unit, DiscoveryResolution input, EnterpriseStore store, HttpContext context) =>
            store.Resolve(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/policy", (string unit, PolicyEdit input, EnterpriseStore store, HttpContext context) =>
            store.Policy(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/mapping", (string unit, EnterpriseMapping input, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.SaveMapping(unit, input);
        });
        api.MapPost("/{unit}/map-preview", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context);
            return store.PreviewMapping(unit);
        });
        api.MapPost("/{unit}/import", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "preparer");
            return store.ImportMapped(unit);
        });
    }

    private static EngagementActor Actor(string unit, HttpContext context, string? role = null)
    {
        EnterpriseStore.RequireUnit(unit);
        return EngagementActor.InTeam(unit, context.Request.Headers["X-Review-Actor"].ToString(), role);
    }
}

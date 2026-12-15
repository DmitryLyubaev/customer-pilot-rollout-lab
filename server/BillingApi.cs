internal static class BillingApi
{
    internal static void MapBilling(this WebApplication app)
    {
        var billing = app.MapGroup("/api/billing");
        billing.MapGet("/", () => new { enabled = true });
        billing.MapPost("/prepare", (BillingFixture fixture) => fixture.Prepare());
        billing.MapGet("/{provider}/preview", (string provider, string mode, BillingDesk desk) => desk.Compare(provider, mode));
        billing.MapGet("/{provider}/register", (string provider, BillingDesk desk) => desk.Register(provider));
    }
}

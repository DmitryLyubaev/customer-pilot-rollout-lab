internal static class BillingApi
{
    internal static void MapBilling(this WebApplication app)
    {
        var billing = app.MapGroup("/api/billing");
        billing.MapGet("/", () => new { enabled = true });
        billing.MapGet("/benchmark", () => BillingBenchmark.Run());
        billing.MapGet("/dataset", () =>
        {
            var fixture = BillingDataset.Create();
            return new { seed=BillingDataset.Seed, visits=fixture.Visits.Length,
                previewRows=fixture.Preview.Length, labelledDiscrepancies=fixture.Visits.Count(v => v.ExpectedHold) };
        });
        billing.MapGet("/batches/latest", async (BillingBatchStore batches) => new { batch = await batches.Latest() });
        billing.MapPost("/batches", (BillingBatchStore batches) => batches.Start());
        billing.MapPost("/batches/{id:guid}/page", (Guid id, BillingBatchStore batches) => batches.Page(id));
        billing.MapPost("/batches/{id:guid}/finish", (Guid id, BillingBatchStore batches) => batches.Finish(id));
        billing.MapPost("/prepare", (BillingFixture fixture) => fixture.Prepare());
        billing.MapPost("/{provider}/prepare", (string provider, BillingFixture fixture) => fixture.Prepare(provider));
        billing.MapGet("/{provider}/preview", (string provider, string mode, BillingDesk desk) => desk.Compare(provider, mode));
        billing.MapGet("/{provider}/readiness", (string provider, BillingDesk desk) => desk.Readiness(provider));
        billing.MapPost("/{provider}/retest", (string provider, RecordRetest input, BillingDesk desk) => desk.Retest(provider,input))
            .RequireBillingRole("supervisor");
        billing.MapGet("/{provider}/export", (string provider, BillingDesk desk) => desk.Export(provider));
        billing.MapPost("/{provider}/amend", (string provider, WorkOrderAmendment input, BillingDesk desk) => desk.Amend(provider,input))
            .RequireBillingRole("supervisor");
        billing.MapGet("/{provider}/register", (string provider, BillingDesk desk) => desk.Register(provider));
        billing.MapPost("/{provider}/control", (string provider, BillingPause input, BillingDesk desk) => desk.PauseControl(provider,input))
            .RequireBillingRole("supervisor");
        billing.MapPost("/{provider}/activate", (string provider, SelectInvoice input, BillingDesk desk) => desk.Activate(provider,input))
            .RequireBillingRole("supervisor");
        billing.MapGet("/{provider}/support/{visit}", (string provider, string visit, BillingDesk desk) => desk.Explain(provider,visit))
            .RequireBillingRole("operator");
        billing.MapGet("/{provider}/incidents", (string provider, BillingDesk desk) => desk.Incidents(provider));
        billing.MapPost("/{provider}/incidents/sweep", (string provider, IncidentSweep input, BillingDesk desk) => desk.Sweep(provider,input))
            .RequireBillingRole("operator");
        billing.MapPost("/{provider}/incidents/claim", (string provider, ClaimInvoice input, BillingDesk desk, HttpContext context) =>
            desk.Claim(provider,input,context.Request.Headers["X-Pilot-Actor"].ToString())).RequireBillingRole("operator");
        billing.MapGet("/{provider}/status", (string provider, BillingDesk desk) => desk.Status(provider));
        billing.MapPost("/{provider}/lookup", (string provider, FindInvoice input, BillingDesk desk) => desk.Lookup(provider,input))
            .RequireBillingRole("operator");
        billing.MapPost("/{provider}/issue", (string provider, SelectInvoice input, BillingDesk desk) => desk.Issue(provider,input))
            .RequireBillingRole("supervisor");
        billing.MapPost("/{provider}/approve", (string provider, ReviewInvoice input, BillingDesk desk) => desk.Approve(provider,input))
            .RequireBillingRole("supervisor");
    }

    private static RouteHandlerBuilder RequireBillingRole(this RouteHandlerBuilder endpoint, string role) =>
        endpoint.AddEndpointFilter(async (context, next) =>
            context.HttpContext.Request.Headers["X-Pilot-Role"] == role
                ? await next(context)
                : Results.StatusCode(StatusCodes.Status403Forbidden));
}

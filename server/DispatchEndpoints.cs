internal static partial class DispatchEndpoints
{
    public static void MapDispatch(this WebApplication app)
    {
        var lab = app.MapGroup("/api/rivergum");
        var operations = lab.MapGroup("");
        operations.AddEndpointFilter(BookingEndpoints.OperatorOnly);
        lab.MapGet("/report", (DispatchStore store, DispatcherClient client) => store.GateAsync(client));
        lab.MapGet("/history", (DispatchStore store) => store.History());
        operations.MapPost("/inspect", (LookupRequest input, DispatchStore store, DispatcherClient client) =>
            store.Review(input.Reference, client));
        operations.MapPost("/resolve", (Resolution input, DispatchStore store, DispatcherClient client) =>
            store.Review(input.Reference, client, input));
        lab.MapPost("/correct", async (LookupRequest input, HttpContext context, DispatchStore store) =>
            Persona(context, "partner") ? Results.Ok(await store.Correct(input.Reference)) : Results.StatusCode(403));
        lab.MapGet("/alerts", (DispatchStore store) => store.AlertsAsync());
        operations.MapPost("/observe", (ClockAdvance input, DispatchStore store) => store.AlertsAsync(input.Seconds));
        operations.MapPost("/lookup", (LookupRequest input, DispatchStore store, DispatcherClient partner) =>
            store.Lookup(input.Reference, partner));
        lab.MapGet("/bookings", (DispatchStore store) => store.Bookings());
        lab.MapGet("/pilot", (DispatchStore store) => store.Pilot());
        lab.MapGet("/gate", (DispatchStore store, DispatcherClient client) => store.GateAsync(client));
        operations.MapPost("/pause", (DepotRequest input, DispatchStore store) => store.Pause(input));
        lab.MapPost("/decision", async (DecisionRequest input, HttpContext context, DispatchStore store, DispatcherClient client) =>
            Persona(context, "supervisor") ? Results.Ok(await store.Decide(input, client)) : Results.StatusCode(403));
        operations.MapPost("/activate", (ActivationRequest input, DispatchStore store, DispatcherClient client) =>
            store.Activate(input, client));
        lab.MapGet("/preview", (DispatchStore store) => store.Preview());
        MapDispatcher(lab);
        lab.MapGet("/checks", (DispatchStore store) => store.Checks());
        operations.MapPost("/preflight", (DraftRequest request, DispatcherClient partner, DispatchStore store) =>
            store.Check(request.DraftId, partner));
        lab.MapGet("/draft", async (DispatchStore store) => Results.Json(await store.DraftAsync() ?? new Draft(0, [])));
        operations.MapPost("/validate", (DepotFile file) =>
        {
            var (rows, errors) = DispatchStore.Parse(file.Csv);
            return new { rows, errors };
        });
        operations.MapPost("/draft", async (DepotFile file, DispatchStore store) =>
        {
            var (rows, errors) = DispatchStore.Parse(file.Csv);
            return errors.Count > 0 ? Results.BadRequest(new { errors, error = string.Join(" ", errors) })
                : Results.Ok(await store.ImportAsync(rows));
        });
    }
}

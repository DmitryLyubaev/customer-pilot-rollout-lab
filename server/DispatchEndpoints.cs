internal static partial class DispatchEndpoints
{
    public static void MapDispatch(this WebApplication app)
    {
        var lab = app.MapGroup("/api/rivergum");
        var operations = lab.MapGroup("");
        operations.AddEndpointFilter(BookingEndpoints.OperatorOnly);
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

internal static class BookingEndpoints
{
    public static void MapBookingIncident(this WebApplication app)
    {
        app.MapGet("/api/bookings/{accountId}/{reference}", async (string accountId, string reference,
            BookingStore store, CancellationToken cancellation) =>
        {
            var booking = await store.BookingAsync(accountId, reference, cancellation);
            return booking is null ? NotFound() : Results.Ok(booking);
        });

        app.MapPost("/api/partner/callback", async (PartnerCallback callback, BookingStore store, CancellationToken cancellation) =>
        {
            if (!Identifier(callback.AccountId) || !Identifier(callback.BookingReference) ||
                !Identifier(callback.PartnerEventId) || callback.Status is not ("BOOKED" or "CONFIRMED"))
                return Results.BadRequest(new { error = "Use a demo account, booking reference, event ID and partner status." });
            try
            {
                return Results.Accepted(value: await store.ReceiveAsync(callback, cancellation));
            }
            catch (UnknownBooking)
            {
                return NotFound();
            }
            catch (BookingConflict error)
            {
                return Results.Conflict(new { error = error.Message });
            }
        });

        app.MapGet("/api/support/{accountId}/{reference}", async (string accountId, string reference,
            BookingStore store, CancellationToken cancellation) =>
        {
            var timeline = await store.SupportAsync(accountId, reference, cancellation);
            return timeline is null ? NotFound() : Results.Ok(timeline);
        });

        var operations = app.MapGroup("/api/support/{accountId}/{reference}");
        operations.AddEndpointFilter(OperatorOnly);
        operations.MapPost("/mapping", async (string accountId, string reference, BookingStore store,
            CancellationToken cancellation) =>
        {
            var revision = await store.EnableBookedMappingAsync(accountId, reference, cancellation);
            return revision is null ? NotFound() : Results.Ok(new { mappingRevision = revision });
        });
        operations.MapPost("/events/{eventId:guid}/replay", async (string accountId, string reference, Guid eventId,
            BookingStore store, CancellationToken cancellation) =>
        {
            var replay = await store.ReplayAsync(accountId, reference, eventId, cancellation);
            return replay is null ? NotFound() : Results.Accepted(value: replay);
        });
    }

    private static bool Identifier(string? value) =>
        value is { Length: > 0 and <= 48 } && value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-');

    // This header is a local demo persona marker.
    internal static ValueTask<object?> OperatorOnly(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        context.HttpContext.Request.Headers["X-Pilot-Role"] == "operator"
            ? next(context)
            : ValueTask.FromResult<object?>(Results.Json(new { error = "Select the demo operator role." }, statusCode: 403));

    private static IResult NotFound() => Results.NotFound(new { error = "No matching demo booking or event in this account." });
}

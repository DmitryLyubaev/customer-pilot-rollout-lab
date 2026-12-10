using System.Diagnostics;

internal static class BookingTelemetry
{
    public const string SourceName = "PilotRollout.Bookings";
    public static readonly ActivitySource Source = new(SourceName);

    public static Activity? StartReplay(string? originalTraceparent) =>
        StartLinked("pilot.callback.replay", originalTraceparent);

    public static Activity? StartLinked(string name, string? originalTraceparent)
    {
        var original = Parse(originalTraceparent);
        return Source.StartActivity(name, ActivityKind.Internal, Activity.Current?.Context ?? default,
            links: original == default ? null : [new ActivityLink(original)]);
    }

    public static Activity? StartProcessing(string? traceparent) =>
        Source.StartActivity("pilot.callback.process", ActivityKind.Consumer, Parse(traceparent));

    public static string? TraceId(string? traceparent)
    {
        var context = Parse(traceparent);
        return context == default ? null : context.TraceId.ToString();
    }

    public static void Tag(Activity? span, string accountId, string reference, Guid eventId, long? attemptId)
    {
        span?.SetTag("pilot.account_id", accountId);
        span?.SetTag("pilot.booking_reference", reference);
        span?.SetTag("pilot.event_id", eventId.ToString());
        if (attemptId is long attempt) span?.SetTag("pilot.attempt_id", attempt);
    }

    private static ActivityContext Parse(string? traceparent) =>
        ActivityContext.TryParse(traceparent, null, out var context) ? context : default;
}

internal sealed record ReceiptLookup(string Reference, Guid Id);

internal sealed partial class SouthService
{
    internal async Task<bool> Recover(ReceiptLookup input)
    {
        var job = (await Read()).Visit(input.Reference);
        if (job.Change is not { } change || change.Order.Id != input.Id)
            throw new RolloutConflict("Select the original assignment operation.");
        if (change.Receipt != null) return false;
        using var lookup = BookingTelemetry.StartLinked("south.assignment.lookup",change.Traceparent);
        lookup?.SetTag("south.visit",input.Reference);
        lookup?.SetTag("south.operation",input.Id.ToString());
        try
        {
            var receipt = await partner.Field<AssignmentReceipt>($"field/receipt/{input.Id}");
            using var recovery = BookingTelemetry.Source.StartActivity("south.assignment.recovered");
            recovery?.SetTag("south.operation",input.Id.ToString());
            recovery?.SetTag("south.job",job.JobId);
            return await RecordReceipt(change.Order,receipt,sourceIsLive:false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            throw new RolloutConflict("Outcome unverified. Keep the case open and retry lookup only.");
        }
    }
}

internal sealed record SendChange(string Reference, Guid ReviewId);
internal sealed record AssignmentAttempt(AssignmentOrder Order, string Outcome, AssignmentReceipt? Receipt = null, string? Traceparent = null);

internal sealed partial class FieldVisit
{
    public AssignmentAttempt? Change { get; set; }
}

internal sealed partial class SouthService
{
    // Commit the immutable intent in a separate transaction before crossing the HTTP boundary.
    internal async Task<Guid> Send(SendChange input)
    {
        using var send = BookingTelemetry.Source.StartActivity("south.assignment.send");
        var (order, fresh) = await Change(async s =>
        {
            var job = s.Visit(input.Reference);
            if (job.Change is { } previous && previous.Order.Review.Id == input.ReviewId)
                return (previous.Order,false);
            await Eligible(s,job,false);
            if (job.Approval != input.ReviewId || job.Review is not { } review || review.Id != input.ReviewId)
                throw new RolloutConflict("Obtain supervisor approval for the current proposal.");
            CurrentReview(s,job,review);
            var intent = new AssignmentOrder(Guid.NewGuid(),review);
            send?.SetTag("south.visit",job.Reference);
            send?.SetTag("south.operation",intent.Id.ToString());
            job.Change = new(intent,"Checking",Traceparent:send?.Id);
            job.Log(s.Seconds,"Assignment intent saved",intent.Id);
            return (intent,true);
        });
        if (!fresh) return order.Id;
        try
        {
            var receipt = await partner.Field<AssignmentReceipt>("field/change",order);
            await RecordReceipt(order,receipt);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            send?.SetStatus(System.Diagnostics.ActivityStatusCode.Error,"No confirmed receipt");
            await Change(s =>
            {
                var job = s.Visit(input.Reference);
                if (job.Change?.Outcome == "Checking") job.Issue = "Unknown assignment outcome. Look up the operation.";
                return Task.FromResult(true);
            });
        }
        return order.Id;
    }

    private Task<bool> RecordReceipt(AssignmentOrder order, AssignmentReceipt receipt, bool sourceIsLive = true) => Change(s =>
    {
        var review = order.Review;
        var job = s.Visit(review.Reference);
        var e = receipt.Evidence;
        if (job.Change?.Order != order || receipt.Order != order || e.JobId != job.JobId || e.Reference != review.Reference ||
            e.Depot != review.Depot || receipt.Outcome is not ("Applied" or "Refused") ||
            (receipt.Outcome == "Applied" && (e.Operation != order.Id || e.Technician != review.Proposed ||
                e.Revision != review.Revision+1 || e.Code != "SET")))
            throw new RolloutConflict("The receipt does not establish this operation. Escalate to support.");
        if (job.Change.Receipt != null) return Task.FromResult(false);
        job.Change = job.Change with { Outcome = receipt.Outcome, Receipt = receipt };
        if (job.Receive(e,s,"Partner decision") == "Duplicate")
            job.Drain(s,"Verified receipt");
        job.Log(s.Seconds,receipt.Outcome + " · " + e.Technician,order.Id);
        if (e == job.Current && job.Target <= e.Revision && sourceIsLive) job.VerifiedAt = s.Seconds;
        return Task.FromResult(true);
    });
}

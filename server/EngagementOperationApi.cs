using System.Diagnostics;

internal static partial class EngagementApi
{
    private static void MapReviewOperations(RouteGroupBuilder review)
    {
        review.MapPost("/{team}/advance", (string team,ReviewClock input,EngagementStore store,HttpContext context) =>
            store.Advance(team,input.Minutes,Actor(context,team,"partner").Id));
        review.MapPost("/{team}/{id}/reassign", (string team,string id,ReviewReassign input,EngagementStore store,HttpContext context) =>
            store.Reassign(team,id,input,Actor(context,team,"partner").Id));
        review.MapPost("/{team}/uat", (string team,EngagementStore store,HttpContext context) =>
            store.Uat(team,Actor(context,team,"partner").Id));
        review.MapPost("/{team}/pilot", (string team,ReviewPilot input,EngagementStore store,HttpContext context) =>
            store.Pilot(team,input.Action,input.Uat,Actor(context,team,"partner").Id));
        review.MapGet("/{team}/measures", (string team,EngagementStore store,HttpContext context) =>
        {
            Actor(context,team);
            return store.Measures(team);
        });
        review.MapPost("/{team}/{id}/release",async (string team,string id,ReleaseEngagement input,EngagementStore store,HttpContext context) =>
        {
            var actor=Actor(context,team,"partner");
            using var issue=BookingTelemetry.Source.StartActivity("engagement.release");
            issue?.SetTag("review.operation",input.Operation.ToString());
            issue?.SetTag("review.team",team);
            var result=await store.Issue(team,id,input,actor.Id,issue?.Id);
            var log=context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Pilot.Release");
            if (result.Hold is { } hold)
            {
                issue?.SetTag("review.outcome", hold);
                log.LogWarning("Synthetic release held for {ReviewUnit} {ReviewCase} {ReviewOperation} with {ReviewOutcome}", team,id,input.Operation,hold);
                if (hold == "partner_unavailable")
                    return Results.Json(new { code = hold, error = "Partner unavailable before sending. Retry the same operation after checking the partner.", releaseBlocked = true }, statusCode: 503);
                throw new EngagementError(hold, hold switch
                {
                    "retry_budget" => "The outage retry budget is exhausted. Confirm recovery before retrying the same operation.",
                    "retry_original" => "Retry the original unsent operation.",
                    "stale_operation" => "That operation belongs to a different reviewed release.",
                    "unverified_receipt" => "Look up the original unverified receipt before releasing this revision.",
                    _ => "New exercise releases are paused."
                });
            }
            if (result.Delay > 0)
            {
                await Task.Delay(result.Delay, context.RequestAborted);
                if (!result.ReplyLost)
                    await store.VerifyResponse(team,id,input.Operation,actor.Id,"Slow response ready");
            }
            if (!result.ReplyLost || !result.Created) return Results.Ok(result.Receipt);
            log.LogWarning("Synthetic partner committed {ReviewUnit} {ReviewCase} {ReviewOperation} before response loss",team,id,input.Operation);
            issue?.SetTag("review.outcome","Committed");
            issue?.SetStatus(ActivityStatusCode.Error,"The receipt reply was lost");
            return Results.StatusCode(503);
        });
        review.MapGet("/{team}/{id}/receipt/{operation:guid}",async (string team,string id,Guid operation,EngagementStore store,HttpContext context) =>
        {
            var receipt=await store.Receipt(team,id,operation,Actor(context,team).Id);
            using var lookup=BookingTelemetry.StartLinked("engagement.receipt.lookup",receipt.Traceparent);
            lookup?.SetTag("review.operation",operation.ToString());
            lookup?.SetTag("review.team",team);
            context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Pilot.Release")
                .LogInformation("Looked up {ReviewUnit} {ReviewCase} {ReviewOperation} receipt {ReviewReceipt}",team,id,operation,receipt.Id);
            return receipt;
        });
    }
}

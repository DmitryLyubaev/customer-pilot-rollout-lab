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
            var (receipt,created)=await store.Issue(team,id,input,actor.Id,issue?.Id);
            if (!input.LoseReply || !created) return Results.Ok(receipt);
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
            return receipt;
        });
    }
}

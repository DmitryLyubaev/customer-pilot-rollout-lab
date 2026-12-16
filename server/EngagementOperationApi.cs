using System.Diagnostics;

internal static partial class EngagementApi
{
    private static void MapReviewOperations(RouteGroupBuilder review)
    {
        review.MapPost("/{team}/advance", (string team,ReviewClock input,EngagementStore store,HttpContext context) =>
            store.Advance(team,input.Minutes,Actor(context,team,"partner").Id));
        review.MapPost("/{team}/{id}/reassign", (string team,string id,ReviewReassign input,EngagementStore store,HttpContext context) =>
            store.Reassign(team,id,input,Actor(context,team,"partner").Id));
    }
}

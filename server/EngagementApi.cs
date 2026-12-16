internal static partial class EngagementApi
{
    internal static void MapEngagements(this WebApplication app)
    {
        var review = app.MapGroup("/api/engagements");
        MapReviewOperations(review);
        review.MapGet("/{team}", (string team, EngagementStore store, HttpContext context) =>
        {
            Actor(context,team);
            return store.Read(team);
        });
        review.MapGet("/{team}/fixture", (string team, HttpContext context) =>
        {
            Actor(context,team,"preparer");
            return new { csv = EngagementImport.Fixture(team) };
        });
        review.MapPost("/{team}/{id}/submit", (string team,string id,TaskReview input,EngagementStore store,HttpContext context) =>
            store.Submit(team,id,input,Actor(context,team,"preparer").Id));
        review.MapPost("/{team}/{id}/approve", (string team,string id,TaskReview input,EngagementStore store,HttpContext context) =>
            store.Approve(team,id,input,Actor(context,team,"reviewer").Id));
        review.MapPost("/{team}/{id}/sign-off", (string team,string id,ReviewSignOff input,EngagementStore store,HttpContext context) =>
            store.SignOff(team,id,input,Actor(context,team,"partner").Id));
        review.MapPost("/{team}/{id}/evidence", (string team, string id, UploadSchedule input, EngagementStore store, HttpContext context) =>
            store.Evidence(team,id,input,Actor(context,team,"preparer").Id));
        review.MapPost("/{team}/import", (string team, ImportEngagements input, EngagementStore store, HttpContext context) =>
        {
            Actor(context,team,"preparer");
            return store.Import(team,input.Csv,input.DryRun);
        });
    }

    private static EngagementActor Actor(HttpContext context,string team,string? role=null) =>
        EngagementActor.InTeam(team,context.Request.Headers["X-Review-Actor"].ToString(),role);
}

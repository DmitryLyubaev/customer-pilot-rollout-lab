internal static partial class EngagementApi
{
    internal static void MapEngagements(this WebApplication app)
    {
        var review = app.MapGroup("/api/engagements");
        review.MapGet("/{team}", (string team, EngagementStore store) => store.Read(team));
        review.MapGet("/{team}/fixture", (string team) => new { csv = EngagementImport.Fixture(EngagementStore.Team(team)) });
        review.MapPost("/{team}/import", (string team, ImportEngagements input, EngagementStore store) =>
            store.Import(team,input.Csv,input.DryRun));
    }
}

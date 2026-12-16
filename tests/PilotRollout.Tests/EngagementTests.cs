using Npgsql;

[Collection("PostgreSQL")]
public sealed partial class EngagementTests : IAsyncLifetime
{
    private readonly string schema = "pilot_review_" + Guid.NewGuid().ToString("N");
    private NpgsqlDataSource source = null!;
    private EngagementStore Store => new(source);
    private const string Team = "wattle";

    public async Task InitializeAsync()
    {
        source = NpgsqlDataSource.Create(PilotDatabase.ConnectionString(schema,
            Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION")));
        await PilotDatabase.InitializeAsync(source, schema);
    }

    public async Task DisposeAsync()
    {
        await using var cleanup = source.CreateCommand("DROP SCHEMA \"" + schema + "\" CASCADE");
        await cleanup.ExecuteNonQueryAsync();
        await source.DisposeAsync();
    }

    [Fact]
    public async Task DryRunAndRetryReconcileEverySpreadsheetRow()
    {
        var sheet = EngagementImport.Fixture(Team);
        var dry = await Store.Import(Team,sheet,true);
        Assert.Equal(3,dry.Input);
        Assert.Equal(2,dry.Accepted);
        Assert.Single(dry.Held);
        Assert.Empty((await Store.Read(Team)).Cases);
        var first = await Store.Import(Team,sheet,false);
        var retry = await Store.Import(Team,sheet,false);
        Assert.Equal(2,first.Created);
        Assert.Equal(0,retry.Created);
        Assert.Equal(2,retry.Unchanged);
        var cases = (await Store.Read(Team)).Cases;
        Assert.Equal(new[] { "WL-042","WL-043" }, cases.Select(c => c.Id));
        Assert.Equal("approved",cases[0].LegacyStatus);
        Assert.Equal("SRC-042",cases[0].Source);
        Assert.Equal(3,cases[0].Tasks.Count);
    }
}

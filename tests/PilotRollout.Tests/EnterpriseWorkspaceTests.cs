using Npgsql;

[Collection("PostgreSQL")]
public sealed class EnterpriseWorkspaceTests : IAsyncLifetime
{
    private readonly string schema = "pilot_enterprise_" + Guid.NewGuid().ToString("N");
    private NpgsqlDataSource source = null!;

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
    public async Task PolicyEditsRaceUnderTheUnitLockAndPreserveTheV72Workspace()
    {
        var workspace = new EngagementStore(source);
        await workspace.Import("wattle", EngagementImport.Fixture("wattle"), false);
        var enterprise = new EnterpriseStore(workspace);
        async Task<bool> Edit(string reviewer)
        {
            try
            {
                await enterprise.Policy("harbour", "harbour-partner", new(1, 40, reviewer, true));
                return true;
            }
            catch (EngagementError error) when (error.Code == "stale_policy") { return false; }
        }

        var attempts = await Task.WhenAll(Edit("sam"), Edit("lee"));
        Assert.Single(attempts, success => success);
        await PilotDatabase.InitializeAsync(source, schema);
        Assert.Equal(2, (await enterprise.Read("harbour")).Policy.Revision);
        Assert.Equal(1, (await enterprise.Read("ridge")).Policy.Revision);
        var original = await workspace.Read("wattle");
        Assert.Null(original.Enterprise);
        Assert.Equal(["WL-042", "WL-043"], original.Cases.Select(row => row.Id));
    }
}

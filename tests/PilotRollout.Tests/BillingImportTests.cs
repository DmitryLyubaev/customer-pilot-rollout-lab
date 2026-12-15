using Npgsql;

[Collection("PostgreSQL")]
public sealed partial class BillingTests : IAsyncLifetime
{
    private readonly string schema = "pilot_billing_" + Guid.NewGuid().ToString("N");
    private NpgsqlDataSource source = null!;
    private BillingStore Store => new(source);

    public async Task InitializeAsync()
    {
        source = NpgsqlDataSource.Create(PilotDatabase.ConnectionString(schema,
            Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION")));
        await PilotDatabase.InitializeAsync(source, schema);
    }

    public async Task DisposeAsync()
    {
        await using var command = source.CreateCommand("DROP SCHEMA \"" + schema + "\" CASCADE");
        await command.ExecuteNonQueryAsync();
        await source.DisposeAsync();
    }

    private static WorkOrder Order(string visit = "FIN-101", string provider = "rivergum", int revision = 1) =>
        new(provider, visit, "South", "A", 12000, "AUD", revision, "rivergum-1", false);

    [Fact]
    public async Task ImportHoldsMissingIdentityAndPreservesApprovedRevision()
    {
        await Store.Import(Order());
        await Assert.ThrowsAsync<RolloutConflict>(() => Store.Import(Order("")));
        await Assert.ThrowsAsync<RolloutConflict>(() => Store.Import(Order() with { Payer = " " }));
        await Assert.ThrowsAsync<RolloutConflict>(() => Store.Import(Order() with { Cents = 8000 }));
        Assert.Equal(Order(), Assert.Single(await Store.Orders("rivergum")));
    }

    [Fact]
    public async Task ImportScopeAndRevisionSurviveExactRedelivery()
    {
        await Store.Import(Order());
        await Store.Import(Order());
        await Store.Import(Order(provider: "wattle"));
        await Store.Import(Order(revision: 2) with { Payer = "B" });
        await Assert.ThrowsAsync<RolloutConflict>(() => Store.Import(Order()));
        Assert.Equal("B", Assert.Single(await Store.Orders("rivergum")).Payer);
        Assert.Equal("A", Assert.Single(await Store.Orders("wattle")).Payer);
    }
}

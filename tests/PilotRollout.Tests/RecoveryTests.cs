using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

[Collection("PostgreSQL")]
public sealed partial class RecoveryTests : IAsyncLifetime
{
    private const string Juniper = "juniper";
    private const string Missing = "JUN-201";
    private readonly string schema = "pilot_recovery_" + Guid.NewGuid().ToString("N");
    private NpgsqlDataSource dataSource = null!;
    private string ConnectionString => new NpgsqlConnectionStringBuilder(
        PilotDatabase.ConnectionString(schema, Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION")))
        { Pooling = false }.ConnectionString;
    private RecoveryStore Recovery => new(dataSource);
    private BookingStore Bookings => new(dataSource, NullLogger<BookingStore>.Instance);

    public async Task InitializeAsync()
    {
        dataSource = NpgsqlDataSource.Create(ConnectionString);
        await PilotDatabase.InitializeAsync(dataSource, schema);
    }

    [Fact]
    public async Task ComparisonExplainsMissingCallbackWithoutChangingEitherAccount()
    {
        var bookings = Bookings;
        var rollout = new RolloutStore(dataSource);
        var before = await bookings.SupportAsync(Juniper, Missing);
        var cedar = await bookings.SupportAsync("cedar", "CED-204");
        var rolloutBefore = await rollout.StateAsync();

        var row = await CompareAsync(Missing);
        Assert.Equal("MissingCallback", row.Discrepancy);
        Assert.Equal("Pending", row.PortalStatus);
        Assert.Equal("Confirmed", row.PartnerStatus);
        Assert.Equal(row.ExpectedPartnerReference, row.PartnerReference);
        Assert.Equal(0, row.CallbackCount);
        Assert.Equal(0, row.ConfirmationCount);
        Assert.Equal(1, row.SnapshotVersion);
        Assert.Equal(row, await CompareAsync(Missing));
        Assert.Null(await Recovery.ComparisonAsync("cedar"));

        var after = await bookings.SupportAsync(Juniper, Missing);
        var cedarAfter = await bookings.SupportAsync("cedar", "CED-204");
        Assert.Equal(before!.Booking, after!.Booking);
        Assert.Equal(before.Events, after.Events);
        Assert.Equal(before.MappingHistory, after.MappingHistory);
        Assert.Equal(cedar!.Booking, cedarAfter!.Booking);
        Assert.Equal(cedar.Events, cedarAfter.Events);
        Assert.Equal(rolloutBefore.Accounts, (await rollout.StateAsync()).Accounts);
        Assert.False(await bookings.ProcessNextAsync());
    }

    private async Task<ComparisonRow> CompareAsync(string reference) =>
        Assert.Single((await Recovery.ComparisonAsync(Juniper))!.Rows, row => row.Reference == reference);

    public async Task DisposeAsync()
    {
        await using (var db = await dataSource.OpenConnectionAsync())
        await using (var drop = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", db))
            await drop.ExecuteNonQueryAsync();
        await dataSource.DisposeAsync();
    }
}

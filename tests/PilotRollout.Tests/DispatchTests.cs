using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

[Collection("PostgreSQL")]
public sealed partial class DispatchTests : IAsyncLifetime
{
    private readonly string schema = "pilot_dispatch_" + Guid.NewGuid().ToString("N");
    private NpgsqlDataSource source = null!;
    private BookingStore Bookings => new(source, NullLogger<BookingStore>.Instance);

    public async Task InitializeAsync()
    {
        source = NpgsqlDataSource.Create(PilotDatabase.ConnectionString(schema,
            Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION")));
        await PilotDatabase.InitializeAsync(source, schema);
    }

    private async Task<object?> Sql(string sql)
    {
        await using var command = source.CreateCommand(sql);
        return await command.ExecuteScalarAsync();
    }

    private async Task ActivateNorth()
    {
        await Sql("""
            INSERT INTO depot_draft(rows) VALUES ('[{"depot":"North","route":"BNE-N","zone":"Australia/Brisbane"},
              {"depot":"South","route":"BNE-S","zone":"Australia/Brisbane"}]');
            INSERT INTO dispatch_check(draft_id,contract,generation,passed,action) VALUES (1,'dispatch-1',1,true,'');
            """);
        var store = new DispatchStore(source);
        var preview = await store.Preview();
        var signed = await store.Decide(new("North", preview.Evidence, true, "Accepted"));
        await store.Activate(new("North", signed.Id));
    }

    [Fact]
    public async Task FailureAfterEnqueueRollsBackConfirmationAndIntentTogether()
    {
        await ActivateNorth();
        await Bookings.ReceiveAsync(new("rivergum","RG-N-101","first","CONFIRMED"));
        await Sql("ALTER TABLE callback_attempt ADD CONSTRAINT reject_completion CHECK(outcome <> 'Applied') NOT VALID");
        await Assert.ThrowsAsync<PostgresException>(() => Bookings.ProcessNextAsync());
        Assert.Equal(0L, await Sql("SELECT count(*) FROM dispatch_intent"));
        Assert.Equal("Pending", (await Bookings.BookingAsync("rivergum", "RG-N-101"))!.Status);
        await Sql("ALTER TABLE callback_attempt DROP CONSTRAINT reject_completion");
        Assert.True(await Bookings.ProcessNextAsync());
        Assert.Equal(1L, await Sql("SELECT count(*) FROM dispatch_intent"));
    }

    [Fact]
    public async Task PartnerKeepsOneJobAndRejectsDifferentDataForItsKey()
    {
        var job = new JobFields("RG-N-101","North","BNE-N","2026-12-08 13:00");
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        var calls = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            PartnerBook.Create("same", job, source, context)));
        Assert.All(calls, result => Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.Ok<PartnerJob>>(result));
        var conflict = await PartnerBook.Create("same", job with { Route = "BNE-S" }, source, context);
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.Conflict<PartnerJob>>(conflict);
        Assert.Equal(1L, await Sql("SELECT count(*) FROM partner_job"));
        Assert.Equal(3L, await Sql("SELECT count(*) FROM partner_request"));
    }

    [Fact]
    public async Task PartnerDeduplicationUsesTheOriginalRequestEvenWhenTheRecordedRouteDiffers()
    {
        var fields = new JobFields("RG-N-103","North","BNE-N","2026-12-08 15:00");
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        var key = DispatchStore.ExternalKey(fields.Booking);
        await PartnerBook.Create(key, fields, source, context);
        var retry = await PartnerBook.Create(key, fields, source, context);
        var job = Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.Ok<PartnerJob>>(retry).Value!;
        Assert.Equal("BNE-S", job.Fields.Route);
        var changed = await PartnerBook.Create(key, job.Fields, source, context);
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.Conflict<PartnerJob>>(changed);
        Assert.Equal(1L, await Sql("SELECT count(*) FROM partner_job"));
    }

    [Fact]
    public async Task EarlierAccountsNeverGenerateRivergumIntents()
    {
        await ActivateNorth();
        var bookings = Bookings;
        await bookings.ReceiveAsync(new("juniper","JUN-104","control","CONFIRMED"));
        await bookings.ReceiveAsync(new("cedar","CED-204","control","CONFIRMED"));
        Assert.True(await bookings.ProcessNextAsync());
        Assert.True(await bookings.ProcessNextAsync());
        Assert.Equal(0L, await Sql("SELECT count(*) FROM dispatch_intent"));
        Assert.Equal(0L, await Sql("SELECT count(*) FROM partner_request"));
    }

    public async Task DisposeAsync()
    {
        await Sql($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE");
        await source.DisposeAsync();
    }
}

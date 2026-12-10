using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

[Collection("PostgreSQL")]
public sealed class BookingIncidentTests : IAsyncLifetime
{
    private const string Juniper = "juniper";
    private const string Booking = "JUN-104";
    private const string Cedar = "cedar";
    private const string CedarBooking = "CED-204";
    private static readonly PartnerCallback Incident = new(Juniper, Booking, "DEMO-JUN-104-BOOKED", "BOOKED");
    private readonly string schema = "pilot_xunit_" + Guid.NewGuid().ToString("N");
    private NpgsqlDataSource dataSource = null!;
    private string ConnectionString => PilotDatabase.ConnectionString(schema, Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION"));
    private BookingStore Store => new(dataSource, NullLogger<BookingStore>.Instance);

    public async Task InitializeAsync()
    {
        dataSource = NpgsqlDataSource.Create(ConnectionString);
        await PilotDatabase.InitializeAsync(dataSource, schema);
    }

    [Fact]
    public async Task NormalConfirmationSurvivesDuplicateDeliveryAndRejectsConflictingRedelivery()
    {
        var store = Store;
        var normal = Incident with { Status = "CONFIRMED" };
        var receipt = await store.ReceiveAsync(normal);
        Assert.True(await store.ProcessNextAsync());
        var duplicate = await store.ReceiveAsync(normal);
        Assert.Equal(receipt.EventId, duplicate.EventId);
        Assert.True(duplicate.Duplicate);
        await Assert.ThrowsAsync<BookingConflict>(() => store.ReceiveAsync(Incident));
        Assert.False(await store.ProcessNextAsync());

        var state = await ReadAsync(store);
        Assert.Equal("Confirmed", state.Booking.Status);
        Assert.Equal(1, state.ConfirmationCount);
        var callback = Assert.Single(state.Events);
        Assert.Equal(1, callback.DuplicateCount);
        Assert.Equal("Applied", Assert.Single(callback.Attempts).Outcome);
    }

    [Fact]
    public async Task AFailedCallbackCanBeDiagnosedAndReplayedWithoutChangingCedarOrRollout()
    {
        var store = Store;
        var cedarBefore = await store.BookingAsync(Cedar, CedarBooking);
        Assert.Equal("Confirmed", cedarBefore?.Status);

        var rollout = new RolloutStore(dataSource);
        var state = await rollout.StateAsync();
        var revision = await rollout.SaveCandidateAsync(new(state.Candidate.Id, "Local", "14:00"), new TimeOnly(14, 0));
        var accepted = await rollout.RunAcceptanceAsync(new(revision));
        await rollout.ActivateAsync(new(revision, accepted));

        var receipt = await store.ReceiveAsync(Incident);
        Assert.True(await store.ProcessNextAsync());
        var failed = await ReadAsync(store);
        Assert.Equal("Pending", failed.Booking.Status);
        Assert.Equal(revision, failed.Booking.ActiveRevision);
        Assert.Equal(0, failed.ConfirmationCount);
        var original = Assert.Single(failed.Events);
        Assert.Equal(receipt.EventId, original.Id);
        Assert.Equal("BOOKED", original.PartnerStatus);
        var failedAttempt = Assert.Single(original.Attempts);
        Assert.Equal("Failed", failedAttempt.Outcome);
        Assert.Equal("UNMAPPED_STATUS", failedAttempt.ErrorCode);
        Assert.Equal(1, failedAttempt.MappingRevision);
        Assert.Null(await store.SupportAsync(Cedar, Booking));
        Assert.Null(await store.ReplayAsync(Cedar, CedarBooking, original.Id));

        Assert.Equal(2, await store.EnableBookedMappingAsync(Juniper, Booking));
        var replay = await store.ReplayAsync(Juniper, Booking, original.Id);
        Assert.Equal(original.Id, replay?.EventId);
        Assert.True(await store.ProcessNextAsync());

        var recovered = await ReadAsync(store);
        Assert.Equal("Confirmed", recovered.Booking.Status);
        Assert.Equal(1, recovered.ConfirmationCount);
        Assert.Equal(revision, recovered.Booking.ActiveRevision);
        Assert.Equal(cedarBefore, await store.BookingAsync(Cedar, CedarBooking));
        var applied = Assert.Single(recovered.Events).Attempts.Single(attempt => attempt.Id == replay!.AttemptId);
        Assert.Equal("Applied", applied.Outcome);
        Assert.Equal("Replay", applied.Kind);
        Assert.Equal(2, applied.MappingRevision);
        Assert.Equal(new[] {1, 2}, recovered.MappingHistory.Select(entry => entry.Revision));
        Assert.Single((await rollout.StateAsync()).History);
    }

    [Fact]
    public async Task ConcurrentReplaysAndRestartLeaveOneConfirmationAndAllAttempts()
    {
        var store = Store;
        var receipt = await store.ReceiveAsync(Incident);
        Assert.True(await store.ProcessNextAsync());
        await store.EnableBookedMappingAsync(Juniper, Booking);
        var replays = await Task.WhenAll(
            store.ReplayAsync(Juniper, Booking, receipt.EventId),
            store.ReplayAsync(Juniper, Booking, receipt.EventId));
        Assert.NotEqual(replays[0]?.AttemptId, replays[1]?.AttemptId);
        Assert.Equal(2, Assert.Single((await ReadAsync(store)).Events).Attempts.Count(a => a.Outcome == "Queued"));

        // Use independent data sources, as a fresh host and a racing consumer would.
        await using var restartedDataSource = NpgsqlDataSource.Create(ConnectionString);
        var restarted = new BookingStore(restartedDataSource, NullLogger<BookingStore>.Instance);
        await Task.WhenAll(store.ProcessNextAsync(), restarted.ProcessNextAsync());
        Assert.False(await restarted.ProcessNextAsync());
        var later = await restarted.ReplayAsync(Juniper, Booking, receipt.EventId);
        Assert.Equal(receipt.EventId, later?.EventId);
        Assert.True(await restarted.ProcessNextAsync());

        var state = await ReadAsync(restarted);
        Assert.Equal(1, state.ConfirmationCount);
        var attempts = Assert.Single(state.Events).Attempts;
        Assert.Equal("Failed", attempts[0].Outcome);
        Assert.Single(attempts, attempt => attempt.Outcome == "Applied");
        Assert.Equal(2, attempts.Count(attempt => attempt.Outcome == "AlreadyApplied"));
    }

    [Fact]
    public async Task TheOriginalTraceParentsProcessingAndReplayLinksBackToIt()
    {
        var spans = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == BookingTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => spans.Add(activity)
        };
        ActivitySource.AddActivityListener(listener);
        var store = Store;
        var receipt = await store.ReceiveAsync(Incident);
        Assert.True(await store.ProcessNextAsync());
        await store.EnableBookedMappingAsync(Juniper, Booking);
        await store.ReplayAsync(Juniper, Booking, receipt.EventId);
        Assert.True(await store.ProcessNextAsync());

        var eventSpans = spans.Where(span => (string?)span.GetTagItem("pilot.event_id") == receipt.EventId.ToString()).ToArray();
        var receive = Assert.Single(eventSpans, span => span.OperationName == "pilot.callback.receive");
        var replay = Assert.Single(eventSpans, span => span.OperationName == "pilot.callback.replay");
        Assert.NotEqual(receive.TraceId, replay.TraceId);
        Assert.Contains(replay.Links, link => link.Context.SpanId == receive.SpanId && link.Context.TraceId == receive.TraceId);
        var failed = Assert.Single(eventSpans, span => span.OperationName == "pilot.callback.process" && span.ParentSpanId == receive.SpanId);
        Assert.Equal(ActivityStatusCode.Error, failed.Status);
        Assert.Equal("UNMAPPED_STATUS", failed.GetTagItem("error.type"));
        Assert.Contains(eventSpans, span => span.OperationName == "pilot.callback.process" && span.ParentSpanId == replay.SpanId);
        var callback = Assert.Single((await ReadAsync(store)).Events);
        Assert.Equal(receive.TraceId.ToString(), callback.TraceId);
        Assert.Equal(replay.TraceId.ToString(), callback.Attempts[1].TraceId);
    }

    private static async Task<SupportSnapshot> ReadAsync(BookingStore store) =>
        Assert.IsType<SupportSnapshot>(await store.SupportAsync(Juniper, Booking));

    public async Task DisposeAsync()
    {
        // Only this fixture's generated schema is removed.
        await using (var db = await dataSource.OpenConnectionAsync())
        await using (var drop = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", db))
            await drop.ExecuteNonQueryAsync();
        await dataSource.DisposeAsync();
    }
}

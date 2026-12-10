public sealed partial class RecoveryTests
{
    private const string FirstBatchBooking = "JUN-301";
    private const string SecondBatchBooking = "JUN-302";

    [Fact]
    public async Task CheckpointAndRestartPreserveBatchOutcomesAndResumeOnlyQueuedWork()
    {
        await EnablePilotAsync();
        var cedar = await Bookings.BookingAsync("cedar", "CED-204");
        var initial = Assert.IsType<RecoveryBatch>(await Recovery.CreateBatchAsync(Juniper, await ReviewBatchAsync()));

        var firstWorker = Bookings;
        Assert.True(await firstWorker.ProcessNextAsync());
        Assert.False(await firstWorker.ProcessNextAsync());
        var saved = Assert.IsType<RecoveryBatch>(await Recovery.BatchAsync(Juniper, initial.Id));
        Assert.Equal("Interrupted", saved.Status);
        Assert.Equal(new[] { "Applied", "Queued", "Duplicate", "Conflict" }, saved.Items.Select(item => item.Outcome));
        Assert.Equal(0, (await CompareAsync(SecondBatchBooking)).ConfirmationCount);

        var restartedWorker = Bookings;
        Assert.True(await restartedWorker.ProcessNextAsync());
        Assert.False(await restartedWorker.ProcessNextAsync());
        var resumed = Assert.IsType<RecoveryBatch>(await Recovery.BatchAsync(Juniper, null));
        Assert.Equal(initial.Id, resumed.Id);
        Assert.Equal("NeedsInvestigation", resumed.Status);
        Assert.Equal(new[] { "Applied", "Applied", "Duplicate", "Conflict" }, resumed.Items.Select(item => item.Outcome));
        Assert.Equal(SecondBatchBooking, Assert.Single(resumed.Items, item => item.Resumed).Reference);
        Assert.Equal(1, (await CompareAsync(FirstBatchBooking)).ConfirmationCount);
        Assert.Equal(1, (await CompareAsync(SecondBatchBooking)).ConfirmationCount);
        Assert.Equal(1, (await CompareAsync("JUN-303")).ConfirmationCount);
        Assert.Equal(0, (await CompareAsync("JUN-304")).ConfirmationCount);
        Assert.Null(await Recovery.BatchAsync("cedar", initial.Id));
        Assert.Equal(cedar, await Bookings.BookingAsync("cedar", "CED-204"));
    }

    [Fact]
    public async Task AStaleBatchReviewQueuesNothing()
    {
        await EnablePilotAsync();
        var reviewed = await ReviewBatchAsync();
        await ChangeSnapshotVersionAsync(SecondBatchBooking);
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.CreateBatchAsync(Juniper, reviewed));
        Assert.Null(await Recovery.BatchAsync(Juniper, null));
        Assert.False(await Bookings.ProcessNextAsync());
        Assert.Empty((await Bookings.SupportAsync(Juniper, FirstBatchBooking))!.Events);
    }

    private async Task<ReviewBatch> ReviewBatchAsync() =>
        new((await Recovery.ComparisonAsync(Juniper))!.Rows
            .Where(row => row.Reference.StartsWith("JUN-3", StringComparison.Ordinal))
            .Select(row => new ApproveRecovery(row.Reference, row.ReviewToken)).ToArray(), true);
}

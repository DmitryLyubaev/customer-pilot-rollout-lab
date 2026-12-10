public sealed partial class RecoveryTests
{
    [Fact]
    public async Task RecoveryActivationRequiresTheLatestRecordedPassingUatAndIsScopedToJuniper()
    {
        Assert.Equal("Disabled", (await Recovery.PilotAsync(Juniper))?.State);
        var row = await CompareAsync(Missing);
        Assert.Equal("MissingCallback", row.Discrepancy);
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.ApproveAsync(Juniper, new(Missing, row.ReviewToken)));
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.ActivatePilotAsync(Juniper, 1));
        Assert.Null(await Recovery.PilotAsync("cedar"));
        Assert.Null(await Recovery.RunUatAsync("cedar"));
        Assert.Null(await Recovery.ActivatePilotAsync("cedar", 1));

        var previous = (await Recovery.RunUatAsync(Juniper))!.LatestRun!;
        var latest = (await Recovery.RunUatAsync(Juniper))!.LatestRun!;
        Assert.True(latest.Passed);
        Assert.Equal(4, latest.Checks.Count);
        Assert.All(latest.Checks, check => Assert.True(check.Passed));
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.ActivatePilotAsync(Juniper, previous.Id));

        var pilot = (await Recovery.ActivatePilotAsync(Juniper, latest.Id))!;
        Assert.Equal("Active", pilot.State);
        Assert.Equal(latest.Id, pilot.ActiveUatRunId);
        var activation = Assert.Single(pilot.History);
        Assert.Equal("Activated", activation.Action);
        Assert.Equal(latest.Id, activation.UatRunId);
    }

    [Fact]
    public async Task PauseBlocksNewWorkAndPreservesCompletedAndPreviouslyQueuedWork()
    {
        await EnablePilotAsync();
        var cedar = await Bookings.BookingAsync("cedar", "CED-204");
        var completed = await ApproveAsync(Missing);
        await Recovery.QueueAsync(Juniper, completed.Id);
        Assert.True(await Bookings.ProcessNextAsync());
        var before = await Bookings.BookingAsync(Juniper, Missing);

        var queued = await ApproveAsync("JUN-202");
        await Recovery.QueueAsync(Juniper, queued.Id);
        var awaitingApply = await ApproveAsync(FirstBatchBooking);
        var pilot = (await Recovery.PausePilotAsync(Juniper))!;
        Assert.Equal("Paused", pilot.State);
        Assert.Equal(new[] { "Activated", "Paused" }, pilot.History.Select(item => item.Action));
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.QueueAsync(Juniper, awaitingApply.Id));
        var other = await CompareAsync(SecondBatchBooking);
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.ApproveAsync(Juniper, new(other.Reference, other.ReviewToken)));
        var batch = await ReviewBatchAsync();
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.CreateBatchAsync(Juniper, batch));

        Assert.True(await Bookings.ProcessNextAsync());
        Assert.Equal("Applied", (await Recovery.ApprovalAsync(Juniper, queued.Id))?.AttemptOutcome);
        Assert.Equal(1, (await CompareAsync("JUN-202")).ConfirmationCount);
        Assert.Equal("Applied", (await Recovery.ApprovalAsync(Juniper, completed.Id))?.AttemptOutcome);
        Assert.Equal(before, await Bookings.BookingAsync(Juniper, Missing));
        Assert.Equal(1, (await CompareAsync(Missing)).ConfirmationCount);
        Assert.Null(await Recovery.BatchAsync(Juniper, null));
        Assert.Null(await Recovery.PausePilotAsync("cedar"));
        Assert.Equal(cedar, await Bookings.BookingAsync("cedar", "CED-204"));
    }

    private async Task EnablePilotAsync()
    {
        var uat = (await Recovery.RunUatAsync(Juniper))!.LatestRun!;
        Assert.True(uat.Passed);
        Assert.Equal("Active", (await Recovery.ActivatePilotAsync(Juniper, uat.Id))?.State);
    }
}

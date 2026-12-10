using Npgsql;

public sealed partial class RecoveryTests
{
    [Fact]
    public async Task EvidenceChangesInvalidateApprovalAtQueueTimeAndAgainAtProcessing()
    {
        await EnablePilotAsync();
        var stale = await ApproveAsync(Missing);
        await ChangeSnapshotVersionAsync(Missing);
        await Assert.ThrowsAsync<RecoveryConflict>(() => Recovery.QueueAsync(Juniper, stale.Id));
        Assert.Equal("Stale", (await Recovery.ApprovalAsync(Juniper, stale.Id))?.Status);
        Assert.False(await Bookings.ProcessNextAsync());

        var fresh = await ApproveAsync(Missing);
        var queued = await Recovery.QueueAsync(Juniper, fresh.Id);
        Assert.Equal(queued, await Recovery.QueueAsync(Juniper, fresh.Id));
        await ChangeSnapshotVersionAsync(Missing);
        Assert.True(await Bookings.ProcessNextAsync());
        var outcome = await Recovery.ApprovalAsync(Juniper, fresh.Id);
        Assert.Equal("Failed", outcome?.AttemptOutcome);
        Assert.Equal("STALE_REVIEW", outcome?.ErrorCode);
        Assert.Null(await Bookings.ReplayAsync(Juniper, Missing, outcome!.EventId!.Value));
        Assert.Equal(0, (await CompareAsync(Missing)).ConfirmationCount);
        Assert.Equal("Pending", (await Bookings.BookingAsync(Juniper, Missing))?.Status);
    }

    [Fact]
    public async Task AnApprovedRepairAndALateCallbackShareOneConfirmation()
    {
        await EnablePilotAsync();
        var cedar = await Bookings.BookingAsync("cedar", "CED-204");
        var approval = await ApproveAsync(Missing);
        Assert.Null(await Recovery.QueueAsync("cedar", approval.Id));
        var queued = await Recovery.QueueAsync(Juniper, approval.Id);
        Assert.True(await Bookings.ProcessNextAsync());
        var applied = await Recovery.ApprovalAsync(Juniper, approval.Id);
        Assert.Equal(queued?.EventId, applied?.EventId);
        Assert.Equal("Applied", applied?.AttemptOutcome);

        await Bookings.ReceiveAsync(new PartnerCallback(Juniper, Missing, "DEMO-LATE", "CONFIRMED"));
        Assert.True(await Bookings.ProcessNextAsync());
        var timeline = (await Bookings.SupportAsync(Juniper, Missing))!;
        Assert.Equal("Confirmed", timeline.Booking.Status);
        Assert.Equal(1, timeline.ConfirmationCount);
        Assert.Contains(timeline.Events, callback => callback.Attempts.Any(attempt => attempt.Outcome == "AlreadyApplied"));
        Assert.Equal(cedar, await Bookings.BookingAsync("cedar", "CED-204"));
    }

    [Fact]
    public async Task ACallbackReceivedBeforeWorkerProcessingPreventsTheQueuedRepair()
    {
        await EnablePilotAsync();
        var approval = await ApproveAsync(Missing);
        await Recovery.QueueAsync(Juniper, approval.Id);
        await Bookings.ReceiveAsync(new PartnerCallback(Juniper, Missing, "DEMO-ARRIVED-EARLY", "CONFIRMED"));
        Assert.True(await Bookings.ProcessNextAsync());
        Assert.Equal("STALE_REVIEW", (await Recovery.ApprovalAsync(Juniper, approval.Id))?.ErrorCode);
        Assert.True(await Bookings.ProcessNextAsync());
        Assert.Equal(1, (await CompareAsync(Missing)).ConfirmationCount);
    }

    private async Task<RecoveryApproval> ApproveAsync(string reference)
    {
        var evidence = await CompareAsync(reference);
        return Assert.IsType<RecoveryApproval>(await Recovery.ApproveAsync(Juniper, new(reference, evidence.ReviewToken)));
    }

    private async Task ChangeSnapshotVersionAsync(string reference)
    {
        await using var db = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE partner_snapshot SET snapshot_version = snapshot_version + 1
            WHERE account_id = 'juniper' AND booking_reference = $1
            """, db);
        command.Parameters.Add(new NpgsqlParameter { Value = reference });
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }
}

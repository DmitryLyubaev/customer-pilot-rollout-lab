public sealed partial class BillingTests
{
    [Fact]
    public void FixedSeedOracleIdentifiesFiftyDiscrepanciesWithMatchingTotals()
    {
        var benchmark = BillingBenchmark.Run();
        Assert.Equal(10_000, benchmark.Visits);
        Assert.Equal(9990, benchmark.PreviewRows);
        Assert.Equal(20, benchmark.WarrantyVisits);
        Assert.Equal(benchmark.ExpectedCents, benchmark.ObservedCents);
        Assert.Equal((0,50,0,0), (benchmark.TotalsOnly.Caught,benchmark.TotalsOnly.Missed,
            benchmark.TotalsOnly.FalseHolds,benchmark.TotalsOnly.Flagged));
        Assert.Equal((50,0,0,50), (benchmark.Indexed.Caught,benchmark.Indexed.Missed,
            benchmark.Indexed.FalseHolds,benchmark.Indexed.Flagged));
        Assert.Equal(benchmark.Indexed.Flagged, benchmark.FullScan.Flagged);
    }

    [Fact]
    public async Task ConcurrentPagesAndAReopenedStoreMatchAnUninterruptedComparison()
    {
        var batch = new BillingBatchStore(source);
        var first = await batch.Start();
        await Task.WhenAll(batch.Page(first.Id),batch.Page(first.Id));
        Assert.Equal(500,(await batch.Read(first.Id)).Checked);
        var reopened = new BillingBatchStore(source);
        var resumed = await reopened.Finish(first.Id);
        var fresh = await reopened.Finish((await reopened.Start()).Id);
        Assert.Equal(10_000,resumed.Checked);
        Assert.Equal(50,resumed.Held);
        Assert.Equal(fresh.Evidence,resumed.Evidence);
        Assert.Equal("HOLD",resumed.Decision);
        Assert.Equal(resumed,await reopened.Page(resumed.Id));
    }
}

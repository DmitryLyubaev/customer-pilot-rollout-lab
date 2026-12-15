public sealed partial class BillingTests
{
    [Fact]
    public void EqualTotalsHoldBothDistinctPayerAmounts()
    {
        var expected = BillingFixture.PrimaryOrders();
        InvoiceLine[] observed = [
            new("rivergum","FIN-101","A","AUD",8000),
            new("rivergum","FIN-102","B","AUD",12000)
        ];
        var report = BillingComparison.Compare(expected, observed, expected.ToDictionary(o => o.Visit,
            _ => new CompletionEvidence(true, Guid.Empty, 4, "Verified")));
        Assert.True(report.TotalsMatch);
        Assert.False(report.Clear);
        Assert.Equal(new[] { "FIN-101", "FIN-102" }, report.Rows.Where(r => r.Hold).Select(r => r.Visit));
    }

    [Fact]
    public void WarrantyInvoiceIsHeldEvenWhenItsAmountIsZero()
    {
        var expected = BillingFixture.PrimaryOrders()[2..];
        var proof = new Dictionary<string,CompletionEvidence> { ["FIN-103"] = new(true,Guid.Empty,4,"Verified") };
        var disallowed = BillingComparison.Compare(expected,[BillingComparison.ExpectedLine(expected[0])],proof);
        Assert.True(disallowed.TotalsMatch);
        Assert.Equal("Warranty invoice forbidden, including A$0",Assert.Single(disallowed.Rows).Reason);
        Assert.False(disallowed.Clear);
        Assert.True(BillingComparison.Compare(expected,[],proof).Clear);
    }

    [Fact]
    public void MissingDuplicateUnexpectedAndUnverifiedCompletionAreDistinctHolds()
    {
        var expected = BillingFixture.PrimaryOrders();
        InvoiceLine[] observed = [
            new("rivergum","FIN-102","B","AUD",8000),
            new("rivergum","FIN-102","B","AUD",8000),
            new("rivergum","OTHER","A","AUD",0)
        ];
        var report = BillingComparison.Compare(expected, observed, new Dictionary<string,CompletionEvidence>());
        Assert.Equal(new[] { "Missing partner row", "Duplicate partner rows", "Completion evidence unavailable", "Unexpected partner row" },
            report.Rows.Select(r => r.Reason));
        Assert.All(report.Rows, r => Assert.True(r.Hold));
    }
}

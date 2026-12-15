public sealed partial class BillingTests
{
    [Fact]
    public void BothSourceContractsMapThroughTheSameRules()
    {
        var first = BillingProfiles.Get("rivergum");
        var second = BillingProfiles.Get("wattle");
        Assert.Equal("FIN-101",first.Orders()[0].Visit);
        Assert.Equal("FIN-101",second.Orders()[0].Visit);
        Assert.NotEqual(first.Orders()[0].Payer,second.Orders()[0].Payer);
        Assert.NotEqual(first.Orders()[0].Mapping,second.Orders()[0].Mapping);
        Assert.True(first.Orders().Single(o => o.Visit == "FIN-103").Warranty);
        Assert.True(second.Orders().Single(o => o.Visit == "FIN-103").Warranty);
        Assert.NotEqual(first.DispatchReference("FIN-101"),second.DispatchReference("FIN-101"));
    }
}

public sealed partial class BillingTests
{
    [Fact]
    public void ConfirmationNeedsCurrentContiguousCompletionEvidence()
    {
        FieldEvent Event(int n, string code) => new(Guid.NewGuid(), 7, "FIN-101", "South", n, "Cam", code, null);
        FieldEvent[] events = [Event(1,"SET"), Event(2,"GO"), Event(3,"SITE"), Event(4,"DONE")];
        Assert.Equal(events[3].Id, BillingCompletion.Verify("FIN-101", "South", 7, events, events[3]).EventId);
        Assert.False(BillingCompletion.Verify("FIN-101", "South", 7, events[..3], events[2]).Ready);
        Assert.False(BillingCompletion.Verify("FIN-101", "South", 7, [events[0], events[2], events[3]], events[3]).Ready);
        Assert.False(BillingCompletion.Verify("FIN-101", "South", 7, [..events, Event(3,"SITE")], events[3]).Ready);
        Assert.False(BillingCompletion.Verify("FIN-101", "South", 7, events, events[3] with { Id = Guid.NewGuid() }).Ready);
    }
}

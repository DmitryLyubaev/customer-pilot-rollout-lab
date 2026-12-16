public sealed partial class EngagementTests
{
    [Fact]
    public async Task ReminderEscalationAndReassignmentAreDurableAndVersioned()
    {
        var row=await Prepared();
        await Store.Submit(Team,row.Id,Review(row,"cash"),"wattle-preparer");
        await Store.Advance(Team,35,"wattle-partner");
        await Store.Advance(Team,1,"wattle-partner");
        row=EngagementStore.Case(await Store.Read(Team),row.Id);
        var old=Review(row,"cash");
        Assert.Single(row.History,e=>e.Task=="cash" && e.Action=="Reminder");
        Assert.Single(row.History,e=>e.Task=="cash" && e.Action=="Escalate");
        await Store.Reassign(Team,row.Id,new("cash",old.Version,"wattle-lee","Cover overdue review"),"wattle-partner");
        var fresh=EngagementStore.Case(await Store.Read(Team),row.Id);
        Assert.Equal("stale_review",(await Assert.ThrowsAsync<EngagementError>(()=>Store.Approve(Team,row.Id,old,"wattle-sam"))).Code);
        Assert.Equal(403,(await Assert.ThrowsAsync<EngagementError>(()=>Store.Approve(Team,row.Id,Review(fresh,"cash"),"wattle-sam"))).Status);
        await Store.Approve(Team,row.Id,Review(fresh,"cash"),"wattle-lee");
        Assert.Contains(EngagementStore.Case(await Store.Read(Team),row.Id).History,e=>e.Action=="Approve" && e.Actor=="wattle-lee");
    }

    [Fact]
    public async Task ReleaseIsUniqueAndTheOriginalReceiptSurvivesPauseAndRestart()
    {
        await Signed();
        var row=EngagementStore.Case(await Store.Read(Team),"WL-042");
        var id=Guid.NewGuid();
        var request=new ReleaseEngagement(row.Revision,row.SignOffs[0].Id,id,false);
        var two=await Task.WhenAll(
            Store.Release(Team,row.Id,request,"wattle-partner",null),
            Store.Release(Team,row.Id,request,"wattle-partner",null));
        Assert.Equal(two[0],two[1]);
        await Store.Pilot(Team,"pause",null,"wattle-partner");
        var reopened=new EngagementStore(source);
        Assert.Equal(two[0],await reopened.Receipt(Team,row.Id,id,"wattle-sam"));
        Assert.Equal(two[0],await reopened.Release(Team,row.Id,request,"wattle-partner",null));
        Assert.Equal("stale_operation",(await Assert.ThrowsAsync<EngagementError>(() =>
            reopened.Release(Team,row.Id,request with { Revision=2 },"wattle-partner",null))).Code);
        Assert.Single(EngagementStore.Case(await reopened.Read(Team),row.Id).Receipts);
    }
}

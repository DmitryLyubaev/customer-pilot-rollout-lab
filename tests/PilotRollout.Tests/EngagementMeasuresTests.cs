public sealed partial class EngagementTests
{
    [Fact]
    public async Task MeasuresSeparateCompletedOpenAbandonedAndReworkedTasks()
    {
        var row=await Prepared();
        var initial=Review(row,"cash");
        await Store.Submit(Team,row.Id,initial,"wattle-preparer");
        Assert.Equal("stale_review",(await Assert.ThrowsAsync<EngagementError>(()=>
            Store.Submit(Team,row.Id,initial,"wattle-preparer"))).Code);
        await Store.Advance(Team,10,"wattle-partner");
        row=EngagementStore.Case(await Store.Read(Team),row.Id);
        await Store.Approve(Team,row.Id,Review(row,"cash"),"wattle-sam");
        row=EngagementStore.Case(await Store.Read(Team),row.Id);
        await Store.Submit(Team,row.Id,Review(row,"reconciliation"),"wattle-preparer");
        Assert.Equal(new EngagementMeasures(2,1,0,1,0,1,600,24),await Store.Measures(Team));
        await Store.Advance(Team,1440,"wattle-partner");
        Assert.Equal(new EngagementMeasures(2,1,0,0,1,1,600,24),await Store.Measures(Team));
        await Store.Evidence(Team,row.Id,new("B",[new("L01",10000),new("L02",10000)],"New allocations"),"wattle-preparer");
        Assert.Equal(new EngagementMeasures(2,0,2,2,0,1,600,24),await Store.Measures(Team));
    }
}

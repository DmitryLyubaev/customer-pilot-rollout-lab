public sealed partial class EngagementTests
{
    private async Task<EngagementCase> Prepared(string id="WL-042")
    {
        await Store.Import(Team,EngagementImport.Fixture(Team),false);
        await Store.Evidence(Team,id,new("B",[new("L01",12000),new("L02",8000)],"Initial bank"),"wattle-preparer");
        await Store.Evidence(Team,id,new("F",[new("F01",2500)],"Initial fees"),"wattle-preparer");
        return EngagementStore.Case(await Store.Read(Team),id);
    }

    private static TaskReview Review(EngagementCase row,string id) {
        var task=row.Tasks.Single(t=>t.Id==id);
        return new(id,task.Version,EngagementStore.References(row,task) ?? [],"Evidence checked");
    }

    private async Task Signed()
    {
        await Prepared();
        foreach(var task in new[] {"cash","reconciliation","fees"})
        {
            var row=EngagementStore.Case(await Store.Read(Team),"WL-042");
            if (row.Tasks.Single(t=>t.Id==task).State!="Submitted")
                await Store.Submit(Team,row.Id,Review(row,task),"wattle-preparer");
            row=EngagementStore.Case(await Store.Read(Team),"WL-042");
            await Store.Approve(Team,row.Id,Review(row,task),"wattle-sam");
        }
        var ready=EngagementStore.Case(await Store.Read(Team),"WL-042");
        await Store.SignOff(Team,ready.Id,new(ready.Revision,"Partner checked review pack"),"wattle-partner");
    }

    [Fact]
    public async Task SignOffRequiresIndependentApprovalsAndKeepsAuditEvidence()
    {
        var row=await Prepared();
        var blocked=await Assert.ThrowsAsync<EngagementError>(() =>
            Store.SignOff(Team,row.Id,new(row.Revision,"Partner reviewed"),"wattle-partner"));
        Assert.Equal("incomplete_review",blocked.Code);
        var sent=await Store.Submit(Team,row.Id,Review(row,"cash"),"wattle-preparer");
        var self=await Assert.ThrowsAsync<EngagementError>(() =>
            Store.Approve(Team,row.Id,new("cash",sent.Version,sent.SubmittedEvidence,"Review"),"wattle-preparer"));
        Assert.Equal(403,self.Status);
        await Signed();
        var reopened=EngagementStore.Case(await new EngagementStore(source).Read(Team),row.Id);
        var signoff=Assert.Single(reopened.SignOffs);
        Assert.Equal(1,signoff.Revision);
        Assert.Equal(3,signoff.Approvals.Length);
        Assert.All(reopened.Tasks,t=>Assert.Equal("Approved",t.State));
        Assert.Contains(reopened.History,e=>e is { Action:"Approve", Actor:"wattle-sam" } && e.Evidence.Any(r=>r.Revision=="F1"));
    }

}

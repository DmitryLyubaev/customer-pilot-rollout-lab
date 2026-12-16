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

    [Fact]
    public async Task BankReplacementPreservesFeeApprovalAndRejectsStaleConcurrentActions()
    {
        await Signed();
        var original=EngagementStore.Case(await Store.Read(Team),"WL-042");
        var stale=Review(original,"cash");
        var oldFee=original.Tasks.Single(t=>t.Id=="fees").Approval;
        await Store.Evidence(Team,original.Id,new("B",[new("L01",10000),new("L02",10000)],"Bank replaced"),"wattle-preparer");
        var errors=await Task.WhenAll(Enumerable.Range(0,2).Select(_ =>
            Assert.ThrowsAsync<EngagementError>(()=>Store.Approve(Team,original.Id,stale,"wattle-sam"))));
        Assert.All(errors,e=>Assert.Equal("stale_review",e.Code));
        var state=await Store.Read(Team);
        var changed=EngagementStore.Case(state,original.Id);
        Assert.Equal(2,changed.Revision);
        Assert.Equal(["cash","reconciliation"],changed.Tasks.Where(t=>t.State=="Reopened").Select(t=>t.Id));
        Assert.Equal(oldFee,changed.Tasks.Single(t=>t.Id=="fees").Approval);
        Assert.Equal(1,Assert.Single(changed.SignOffs).Revision);
        Assert.All(EngagementStore.Case(state,"WL-043").Tasks,t=>Assert.Equal("Open",t.State));
    }

    [Fact]
    public async Task MissingDependenciesSendTheAffectedWorkToManualReview()
    {
        await Store.Import(Team,EngagementImport.Fixture(Team),false);
        var id="WL-042";
        await Store.Evidence(Team,id,new("B",[new("L01",12000)],"Bank imported"),"wattle-preparer");
        await Store.Evidence(Team,id,new("B",[new("L01",10000)],"Bank replaced"),"wattle-preparer");
        var changed=EngagementStore.Case(await Store.Read(Team),id);
        Assert.Equal("Manual review",changed.Tasks.Single(t=>t.Id=="fees").State);
        var rejected=await Assert.ThrowsAsync<EngagementError>(() =>
            Store.Submit(Team,id,Review(changed,"fees"),"wattle-preparer"));
        Assert.Equal("manual_review",rejected.Code);
    }
}

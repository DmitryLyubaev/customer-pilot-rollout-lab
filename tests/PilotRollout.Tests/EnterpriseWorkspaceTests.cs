using Npgsql;

[Collection("PostgreSQL")]
public sealed class EnterpriseWorkspaceTests : IAsyncLifetime
{
    private readonly string schema = "pilot_enterprise_" + Guid.NewGuid().ToString("N");
    private NpgsqlDataSource source = null!;

    public async Task InitializeAsync()
    {
        source = NpgsqlDataSource.Create(PilotDatabase.ConnectionString(schema,
            Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION")));
        await PilotDatabase.InitializeAsync(source, schema);
    }

    public async Task DisposeAsync()
    {
        await using var cleanup = source.CreateCommand("DROP SCHEMA \"" + schema + "\" CASCADE");
        await cleanup.ExecuteNonQueryAsync();
        await source.DisposeAsync();
    }

    [Fact]
    public async Task RidgeNeedsFreshExpansionAfterAnExplicitRolloutAndFallback()
    {
        const string unit = "ridge";
        const string actor = "ridge-partner";
        var store = new EnterpriseStore(new EngagementStore(source));
        await store.Resolve(unit,actor,new("held-row-owner","Intake lead routes held rows"));
        await store.CorrectSource(unit,new(1,"KS-042","attach-fee"));
        await store.Assess(unit);
        await store.Compare(unit);
        await store.FreezeBaseline(unit);
        await store.ImportMapped(unit);
        var trial = await store.TrialExpansion(unit,actor);
        Assert.True(trial.Passed);
        await store.ApproveExpansion(unit,actor,new(trial.Stamp,trial.Id,"Approved current expansion evidence"));
        Assert.Equal("Legacy",(await store.Read(unit)).Mode);
        var supervisor = await store.Accept(unit,actor);
        Assert.True(supervisor.Passed);
        await store.Supervise(unit,actor,new(supervisor.Id,"Approved exact rollout"));
        var frozen = await store.Cutover(unit,actor,new("begin"));
        await store.Cutover(unit,actor,new("resume",frozen.Id));
        Assert.Equal("Pilot",(await store.Read(unit)).Mode);
        await store.Cutover(unit,actor,new("fallback",frozen.Id));
        await store.Cutover(unit,actor,new("reconcile"));
        var (state, approval) = await store.ReadOnboarding(unit);
        Assert.Equal("Legacy",state.Mode);
        Assert.Null(approval);
        Assert.Null(state.ExpansionAcceptance);
        Assert.Single(state.ExpansionApprovals);
        Assert.Equal("expansion_hold",(await Assert.ThrowsAsync<EngagementError>(()=>store.Cutover(unit,actor,new("begin")))).Code);
    }

    [Fact]
    public async Task RetriedExpansionApprovalUsesOneRecordAndRequiresTheCurrentAcceptance()
    {
        const string unit = "harbour";
        const string actor = "harbour-partner";
        var store = new EnterpriseStore(new EngagementStore(source));
        await store.Resolve(unit,actor,new("held-row-owner","Intake lead routes held rows"));
        await store.CorrectSource(unit,new(1,"KS-052","assign-owner"));
        await store.Assess(unit);
        await store.Compare(unit);
        await store.FreezeBaseline(unit);
        await store.ImportMapped(unit);
        var uat = await store.TrialExpansion(unit,actor);
        Assert.True(uat.Passed);
        var input = new ExpansionApprovalRequest(uat.Stamp,uat.Id,"Reviewed synthetic scope");
        var approvals = await Task.WhenAll(store.ApproveExpansion(unit,actor,input), store.ApproveExpansion(unit,actor,input));
        Assert.Equal(approvals[0], approvals[1]);
        Assert.Equal("expansion_already_decided",(await Assert.ThrowsAsync<EngagementError>(()=>
            store.ApproveExpansion(unit,actor,input with { Reason = "Different reason" }))).Code);
        var persisted = await store.Read(unit);
        Assert.Single(persisted.ExpansionApprovals);
        Assert.Equal("Legacy",persisted.Mode);
        var latest = await store.TrialExpansion(unit,actor);
        Assert.Equal(uat.Stamp,latest.Stamp);
        Assert.NotEqual(uat.Id,latest.Id);
        Assert.Equal("expansion_hold",(await Assert.ThrowsAsync<EngagementError>(()=>store.ApproveExpansion(unit,actor,input))).Code);
        Assert.Empty((await store.Read("ridge")).ExpansionApprovals);
    }

    [Fact]
    public async Task CommittedSlowResponseRemainsUnverifiedUntilTheOriginalLookup()
    {
        var workspace = new EngagementStore(source);
        var enterprise = new EnterpriseStore(workspace);
        await enterprise.ImportMapped("harbour");
        var operation = Guid.NewGuid();
        await enterprise.Change("harbour", (state, settings) =>
        {
            var row = EngagementStore.Case(state, "KR-042");
            row.Receipts.Add(new(Guid.NewGuid(), operation, row.Revision, Guid.NewGuid(), "fixture-digest",
                state.Now, "harbour-partner", null));
            row.PendingReceiptOperation = operation;
            settings.DelayedResponses.Add(operation);
            return true;
        });
        Assert.Equal(1, (await enterprise.MetricsHealth("harbour")).Unresolved);
        await Assert.ThrowsAsync<EngagementError>(() => workspace.Receipt("harbour", "KR-042", Guid.NewGuid(), "harbour-partner"));
        Assert.Equal(1, (await enterprise.MetricsHealth("harbour")).Unresolved);
        var original = await workspace.Receipt("harbour", "KR-042", operation, "harbour-partner");
        var health = await enterprise.MetricsHealth("harbour");
        Assert.Equal(0, health.Unresolved);
        Assert.Equal(1, health.Verified);
        Assert.Equal(original, await workspace.Receipt("harbour", "KR-042", operation, "harbour-partner"));
        Assert.Single((await enterprise.Read("harbour")).ReceiptVerifications);
    }

    [Fact]
    public async Task ConcurrentSignalsReuseOneUnitIncidentAcrossStoreInstances()
    {
        var first = new EnterpriseStore(new EngagementStore(source));
        var attempts = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => first.Observe("harbour", "harbour-partner", new("slow"))));
        var alert = Assert.Single(attempts.SelectMany(view => view.Alerts).Select(item => item.Id).Distinct());
        var restarted = new EnterpriseStore(new EngagementStore(source));
        var state = await restarted.Read("harbour");
        var incident = Assert.Single(state.Incidents);
        Assert.Equal(alert, Assert.Single(incident.Alerts));
        Assert.Empty((await restarted.Read("ridge")).Incidents);
        var clock = new EngagementStore(source);
        await clock.Advance("harbour", 15, "harbour-partner");
        await Task.WhenAll(first.UpdateIncident("harbour", "harbour-partner", new(incident.Id, "escalate")),
            restarted.UpdateIncident("harbour", "harbour-partner", new(incident.Id, "escalate")));
        Assert.Single(Assert.Single((await first.Read("harbour")).Incidents).Timeline, item => item.Kind == "Escalated");
    }

    [Fact]
    public async Task PolicyEditsRaceUnderTheUnitLockAndPreserveTheV72Workspace()
    {
        var workspace = new EngagementStore(source);
        await workspace.Import("wattle", EngagementImport.Fixture("wattle"), false);
        var enterprise = new EnterpriseStore(workspace);
        async Task<bool> Edit(string reviewer)
        {
            try
            {
                await enterprise.Policy("harbour", "harbour-partner", new(1, 40, reviewer, true));
                return true;
            }
            catch (EngagementError error) when (error.Code == "stale_policy") { return false; }
        }

        var attempts = await Task.WhenAll(Edit("sam"), Edit("lee"));
        Assert.Single(attempts, success => success);
        await PilotDatabase.InitializeAsync(source, schema);
        Assert.Equal(2, (await enterprise.Read("harbour")).Policy.Revision);
        Assert.Equal(1, (await enterprise.Read("ridge")).Policy.Revision);
        var original = await workspace.Read("wattle");
        Assert.Null(original.Enterprise);
        Assert.Equal(["WL-042", "WL-043"], original.Cases.Select(row => row.Id));
    }
}

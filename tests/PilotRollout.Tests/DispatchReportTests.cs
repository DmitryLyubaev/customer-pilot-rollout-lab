using Npgsql;

public sealed partial class DispatchTests
{
    [Fact]
    public async Task MissingIntentIsStillInTheActiveCohortAndExtraJobsRemainVisible()
    {
        await ActivateNorth();
        await Bookings.ReceiveAsync(new("rivergum", "RG-N-101", "report", "CONFIRMED"));
        await Bookings.ProcessNextAsync();
        await Sql("DELETE FROM dispatch_intent");
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        var fields = new JobFields("RG-N-101", "North", "BNE-N", "2026-12-08 13:00");
        var report = await DispatchStore.Reconcile(db, tx, [
            new(1,DispatchStore.ExternalKey(fields.Booking),fields,1),
            new(2,"other",fields with { Booking = "RG-N-999" },1)
        ]);
        Assert.Equal(1, report.Expected);
        Assert.Contains(report.Rows, row => row.Reason == "Missing outbound row");
        Assert.Contains(report.Rows, row => row.Outcome == "Unexpected" && row.JobId == 2);
        Assert.False(report.Eligible);
    }

    [Fact]
    public void DuplicateOrMissingPartnerRecordBlocksAnOtherwiseCompletePilot()
    {
        var cohort = Enumerable.Range(1,3).Select(i =>
        {
            var reference = $"RG-N-10{i}";
            return new ExpectedVisit(reference,new JobFields(reference,"North","BNE-N","13:00"),"Linked",i,null);
        }).ToList();
        var book = cohort.Select(v => new PartnerJob(v.JobId!.Value, DispatchStore.ExternalKey(v.Reference),v.Fields,1)).ToArray();
        Assert.True(DispatchStore.CompareBook(cohort, book, false).Eligible);
        Assert.False(DispatchStore.CompareBook(cohort, book[..2], false).Eligible);
        var duplicate = DispatchStore.CompareBook(cohort, [.. book, book[0] with { Id=4, Key="additional" }], false);
        Assert.False(duplicate.Eligible);
        Assert.Equal(1, duplicate.Duplicates);
        Assert.Contains(duplicate.Rows, r => r.Outcome == "Duplicate");
        var wrongDepot = book[0] with { Id = 4, Key = "other", Fields = book[0].Fields with { Depot = "South" } };
        Assert.False(DispatchStore.CompareBook(cohort, [..book, wrongDepot], false).Eligible);
        Assert.False(DispatchStore.CompareBook(cohort, null, false).Complete);
    }

    [Fact]
    public async Task PopulatedV6UpgradePreservesPriorWorkAcrossTwoRestarts()
    {
        var legacy = schema + "_old";
        await using var data = NpgsqlDataSource.Create(PilotDatabase.ConnectionString(legacy,
            Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION")));
        try
        {
            await using var db = await data.OpenConnectionAsync();
            await using var create = new NpgsqlCommand($"CREATE SCHEMA \"{legacy}\"", db);
            await create.ExecuteNonQueryAsync();
            foreach (var name in new[] { "Schema","BookingSchema","PartnerSnapshot","RecoveryApproval","RecoveryBatch","RecoveryPilot" })
            {
                using var script = new StreamReader(typeof(PilotDatabase).Assembly.GetManifestResourceStream("PilotRollout." + name)!);
                await using var migrate = new NpgsqlCommand(await script.ReadToEndAsync(), db);
                await migrate.ExecuteNonQueryAsync();
            }
            var recovery = new RecoveryStore(data);
            var uat = await recovery.RunUatAsync("juniper");
            var id = uat!.LatestRun!.Id;
            await recovery.ActivatePilotAsync("juniper",id);
            await recovery.PausePilotAsync("juniper");
            for (var i=0; i<3; i++) await PilotDatabase.InitializeAsync(data, legacy);
            var pilot = await recovery.PilotAsync("juniper");
            Assert.Equal("Paused", pilot!.State);
            Assert.Equal(id, pilot.ActiveUatRunId);
            Assert.Equal(2, pilot.History.Count);
            Assert.Empty((await new DispatchStore(data).Pilot()).Active);
            Assert.Equal(2, (await new RolloutStore(data).StateAsync()).Accounts.Count);
        }
        finally
        {
            await Sql($"DROP SCHEMA IF EXISTS \"{legacy}\" CASCADE");
        }
    }
}

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;

public sealed partial class DispatchTests
{
    [Fact]
    public async Task South17RehearsalResumesWithoutBackfill()
    {
        await using var host = await SouthHost();
        var service = host.Services.GetRequiredService<SouthService>();
        await service.Prepare();
        await service.Prepare();
        var report = await host.Services.GetRequiredService<DispatchStore>().GateAsync(host.Services.GetRequiredService<DispatcherClient>());
        Assert.True(report.Eligible);
        Assert.False(report.SouthActive);
        Assert.Equal(3, report.Matched);
        Assert.Equal(3L, await Sql("SELECT count(*) FROM partner_job"));
        Assert.Equal(1L, await Sql("SELECT count(*) FROM dispatch_decision"));
        Assert.Equal("Confirmed", (await Bookings.BookingAsync("rivergum","RG-S-201"))!.Status);
        Assert.Null(await Sql("SELECT job_id FROM dispatch_intent WHERE reference='RG-S-201'"));
    }

    [Fact]
    public async Task South18OnlyLegalProgressExtendsPartnerHistory()
    {
        await using var host = await SouthHost();
        var client = host.Services.GetRequiredService<DispatcherClient>();
        using var reply = await client.SendAsync("jobs/demo", new("RG-S-202","South","BNE-S","13:00"));
        var id = (long)(await Sql("SELECT id FROM partner_job"))!;
        await Assert.ThrowsAsync<RolloutConflict>(() => client.Field<FieldEvent>($"field/{id}", new Progress("SITE")));
        foreach (var code in new[] { "GO", "SITE", "DONE" })
            await client.Field<FieldEvent>($"field/{id}", new Progress(code));
        var log = await client.Field<FieldEvent[]>($"field/{id}/history");
        Assert.Equal(["SET","GO","SITE","DONE"], log.Select(e => e.Code));
        Assert.Equal([1,2,3,4], log.Select(e => e.Revision));
        Assert.All(log, e => Assert.Equal(id, e.JobId));
        Assert.Equal(4, log.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public async Task South19SwappedStatusFailsWithoutAFieldAction()
    {
        await using var host = await SouthHost();
        var desk = host.Services.GetRequiredService<SouthService>();
        await desk.Prepare();
        var wrong = await desk.PreviewMap("Swapped");
        Assert.False(wrong.Passed);
        Assert.Contains(wrong.Rows, r => r.Code=="GO" && r.Proposed=="Assigned" && r.Impact.Contains("second"));
        var fixedMap = await desk.PreviewMap("Standard");
        Assert.True(fixedMap.Passed);
        Assert.NotEqual(wrong.Id, fixedMap.Id);
        Assert.Equal(0L,await Sql("SELECT count(*) FROM technician_history"));
    }

    [Fact]
    public async Task South20OnlyCurrentSouthAcceptanceCanActivate()
    {
        await using var host = await SouthHost();
        var desk = host.Services.GetRequiredService<SouthService>();
        await desk.Prepare();
        var bad = await desk.PreviewMap("Swapped");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Accept(new(bad.Id,"South","Wrong")));
        var first = await desk.PreviewMap("Standard");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Accept(new(first.Id,"North","Other")));
        await desk.Accept(new(first.Id,"South","Shadow matches"));
        var latest = await desk.PreviewMap("Standard");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Enable(first.Id));
        await desk.Accept(new(latest.Id,"South","Checked again"));
        await desk.Enable(latest.Id);
        Assert.Equal(latest.Id,(await desk.Read()).Active!.Id);
        Assert.Equal(3L,await Sql("SELECT count(*) FROM partner_job"));
    }

    private async Task<SouthService> ActiveSouth(SouthFixture host)
    {
        var desk = host.Services.GetRequiredService<SouthService>();
        await desk.Prepare();
        var map = await desk.PreviewMap("Standard");
        await desk.Accept(new(map.Id,"South","Supervisor log matches"));
        await desk.Enable(map.Id);
        return desk;
    }

    [Fact]
    public async Task South21ExactlyThreeJobsAndNoOldVisits()
    {
        await using var host = await SouthHost();
        var desk = host.Services.GetRequiredService<SouthService>();
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Launch());
        Assert.Equal(1L,await Sql("SELECT count(*) FROM dispatch_visit WHERE depot='South'"));
        await StartVisits(host);
        await desk.Launch();
        var state = await desk.Read();
        Assert.Equal(["RG-S-202","RG-S-203","RG-S-204"],state.Jobs.Select(j => j.Reference));
        Assert.All(state.Jobs, j => Assert.Equal("Assigned", j.Status));
        Assert.Equal(3L,await Sql("SELECT count(*) FROM technician_history"));
        Assert.Equal(6L,await Sql("SELECT count(*) FROM partner_job"));
    }

    private async Task<SouthService> StartVisits(SouthFixture host)
    {
        var desk = await ActiveSouth(host);
        await desk.Launch();
        return desk;
    }

    [Fact]
    public async Task South21UpgradePopulated16AndReopenTwice()
    {
        var old = schema + "_v16";
        await using var db = Npgsql.NpgsqlDataSource.Create(PilotDatabase.ConnectionString(old,
            Environment.GetEnvironmentVariable("PILOT_DB_CONNECTION")));
        try
        {
            await using var connection = await db.OpenConnectionAsync();
            async Task Apply(string sql)
            {
                await using var cmd = new Npgsql.NpgsqlCommand(sql,connection);
                await cmd.ExecuteNonQueryAsync();
            }
            await Apply($"CREATE SCHEMA {old}");
            foreach (var version in new[] { "Schema","BookingSchema","PartnerSnapshot","RecoveryApproval",
                "RecoveryBatch","RecoveryPilot","Dispatch7","Dispatch8","Dispatch10","Dispatch11","Dispatch13","Dispatch14","Dispatch16" })
            {
                using var stream = new StreamReader(typeof(PilotDatabase).Assembly.GetManifestResourceStream("PilotRollout." + version)!);
                await Apply(await stream.ReadToEndAsync());
            }
            await Apply("""
                INSERT INTO partner_job(external_key,payload,original_request) VALUES ('old','{"route":"BNE-N"}','{"route":"BNE-N"}');
                UPDATE dispatch_clock SET seconds=301;
                """);
            for (int i=0; i<3; i++) await PilotDatabase.InitializeAsync(db,old);
            await using var verify = db.CreateCommand("""
                SELECT (SELECT seconds FROM dispatch_clock)=301 AND NOT EXISTS(SELECT FROM technician_history)
                AND NOT EXISTS(SELECT FROM south_pilot) AND (SELECT original_request->>'route' FROM partner_job)='BNE-N'
                """);
            Assert.Equal(true,await verify.ExecuteScalarAsync());
        }
        finally { await Sql($"DROP SCHEMA IF EXISTS {old} CASCADE"); }
    }

    [Fact]
    public async Task South22ConcurrentStatusAndConflictingRedelivery()
    {
        await using var host = await SouthHost();
        var service = await StartVisits(host);
        var reference = "RG-S-202";
        var departure = await service.Move(new(reference,"GO",false));
        var received = await Task.WhenAll(service.Notify(departure),service.Notify(departure));
        Assert.Single(received, x => x == "Applied");
        Assert.Single(received, x => x == "Duplicate");
        var stored = (await service.Read()).Visit(reference);
        Assert.Equal("En route",stored.Status);
        Assert.Single(stored.Applied);
        Assert.Equal("Conflict",await service.Notify(departure with { Code = "DONE" }));
        stored = (await service.Read()).Visit(reference);
        Assert.Equal(departure,stored.Inbox.Single(item => item.Revision == 2));
        Assert.Contains("Conflict",stored.Issue);
        Assert.Single(stored.Conflicts);
    }

    [Fact]
    public async Task South23LaterRevisionWaitsForEarlierEvidence()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var first = await desk.Move(new("RG-S-202","GO",false));
        var next = await desk.Move(new("RG-S-202","SITE",true));
        var job = (await desk.Read()).Visit(first.Reference);
        Assert.Equal("Assigned", job.Status);
        Assert.False(job.CanReview);
        Assert.Contains("Gap",job.Issue);
        await desk.Notify(first);
        await desk.Notify(first);
        job = (await desk.Read()).Visit(first.Reference);
        Assert.Equal("On site",job.Status);
        Assert.Equal([first.Id,next.Id],job.Applied);
        Assert.Null(job.Issue);
    }

    [Fact]
    public async Task South24UnmappedNeedsApprovedReplayAndDepotMatch()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var e = await desk.Move(new("RG-S-202","TRAVEL",true));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Notify(e with { Depot = "North" }));
        Assert.Contains("Unmapped",(await desk.Read()).Visit(e.Reference).Issue);
        var preview = await desk.PreviewMap("Extended");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Replay(e.Reference));
        await desk.Accept(new(preview.Id,"South","Supervisor verified travel alias"));
        await desk.Enable(preview.Id);
        Assert.Equal(1,await desk.Replay(e.Reference));
        Assert.Equal(0,await desk.Replay(e.Reference));
        var s = await desk.Read();
        Assert.Equal(e,s.Visit(e.Reference).Current);
        Assert.Equal("En route",s.Visit(e.Reference).Status);
        Assert.Empty(s.Visit("RG-S-203").Applied);
    }

    [Fact]
    public async Task South25SilentDepartureRequiresDueCheck()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var reference = "RG-S-202";
        await desk.Move(new(reference,"GO",false));
        await desk.Check(new(599,"Healthy"));
        Assert.Null((await desk.Read()).Visit(reference).Issue);
        await desk.Check(new(1,"Healthy"));
        var state = await desk.Read();
        Assert.Equal(2,state.Visit(reference).Target);
        Assert.Equal("Assigned",state.Visit(reference).Status);
        Assert.Null(state.Visit("RG-S-203").Issue);
        foreach (var fault in new[] { "Offline","Absent","Stale","Contradictory" })
        {
            await desk.Check(new(600,fault));
            Assert.Contains(fault == "Offline" ? "Unknown" : fault,(await desk.Read()).Visit(reference).Issue);
        }
    }

    [Fact]
    public async Task South26OverlappingRepairUsesFixedUpperBound()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-202";
        foreach (var code in new[] { "GO","SITE","DONE" }) await desk.Move(new(id,code,false));
        await desk.Check(new(600,"Healthy"));
        await desk.Repair(new(id,false,true));
        Assert.Contains("Incomplete",(await desk.Read()).Visit(id).Issue);
        await desk.Repair(new(id,false,false));
        var progress = (await desk.Read()).Visit(id);
        Assert.Equal(3,progress.Current.Revision);
        Assert.Equal(4,progress.Target);
        await desk.Repair(new(id,true,false));
        var final = (await desk.Read()).Visit(id);
        Assert.Equal("Completed",final.Status);
        Assert.Null(final.Issue);
        Assert.Equal(3,final.Applied.Distinct().Count());
        Assert.Equal(6L,await Sql("SELECT count(*) FROM partner_job"));
    }

    [Fact]
    public async Task South26SingleMissingDepartureKeepsItsJob()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-202";
        var original = await desk.Move(new(id,"GO",false));
        await desk.Check(new(600,"Healthy"));
        Assert.Equal(1,await desk.Repair(new(id)));
        var job = (await desk.Read()).Visit(id);
        Assert.Equal("En route",job.Status);
        Assert.Equal(original,job.Current);
        Assert.Single(job.Applied);
        Assert.Equal("Duplicate",await desk.Notify(original));
        Assert.Equal(6L,await Sql("SELECT count(*) FROM partner_job"));
    }

    [Fact]
    public async Task South27OnlyOneOwnerForRepeatedSymptoms()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-202";
        await desk.Move(new(id,"GO",false));
        await desk.Check(new(600,"Healthy"));
        await desk.Check(new(600,"Healthy"));
        var issue = Assert.Single((await desk.Read()).Visit(id).Cases);
        Assert.Equal(600,issue.Opened);
        async Task<string> Claim(string actor)
        {
            try { await desk.Claim(new(id,issue.Id),actor); return "Won"; }
            catch (RolloutConflict ex) { return ex.Message; }
        }
        var result = await Task.WhenAll(Claim("Sam"),Claim("Lee"));
        var owner = (await desk.Read()).Visit(id).OpenCase!.Owner!;
        Assert.Single(result, r => r == "Won");
        Assert.Single(result, r => r.Contains(owner));
        await desk.Note(new(id,issue.Id,"Recheck the original dispatch"),owner);
        Assert.Single((await desk.Read()).Visit(id).OpenCase!.Notes);
        await desk.Repair(new(id));
        Assert.Null((await desk.Read()).Visit(id).OpenCase);
    }

    [Fact]
    public async Task South28SupportReadIsScopedAndHasNoSideEffects()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var original = await Sql("SELECT document::text FROM south_pilot");
        foreach (var id in new[] { "RG-S-201","RG-N-101","JUN-201" })
            await Assert.ThrowsAsync<RolloutConflict>(() => desk.Evidence(id));
        var facts = await desk.Evidence("RG-S-203");
        Assert.Equal("Bea",facts.Technician);
        Assert.Equal(1,facts.Revision);
        Assert.Equal(original,await Sql("SELECT document::text FROM south_pilot"));
    }

    [Fact]
    public async Task South29ChangedProposalAndExpiredOrMovingVisitsNeedFreshReview()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-203";
        var review = await desk.Propose(new(id,"Dee","Shift relief"));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Approve(review with { Proposed = "Cam" }));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Approve(review with { Reason = "Other" }));
        await desk.Check(new(600,"Healthy"));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Approve(review));
        review = await desk.Propose(new(id,"Dee","Fresh evidence"));
        await desk.Move(new(id,"GO",false));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Approve(review));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Propose(new(id,"Dee","Repeat")));
    }

    private async Task<Proposal> ApprovedChange(SouthService desk, string id)
    {
        var proposal = await desk.Propose(new(id,"Dee","Shift relief"));
        await desk.Approve(proposal);
        return proposal;
    }

    [Fact]
    public async Task South30DepartureAfterApprovalRefusesBothClicks()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-203";
        var request = await ApprovedChange(desk,id);
        var original = await desk.Move(new(id,"GO",false));
        var clicks = await Task.WhenAll(desk.Send(new(id,request.Id)),desk.Send(new(id,request.Id)));
        Assert.Single(clicks.Distinct());
        var job = (await desk.Read()).Visit(id);
        Assert.Equal("Refused",job.Change!.Outcome);
        Assert.Equal(original,job.Current);
        Assert.Equal("Bea",job.Current.Technician);
        Assert.Equal(1L,await Sql("SELECT count(*) FROM technician_receipt"));
        Assert.Equal(0L,await Sql("SELECT count(*) FROM technician_history WHERE operation_id IS NOT NULL"));
    }

    [Fact]
    public async Task South30DoubleClickAppliesOneChangeOnAnExistingJob()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-203";
        var request = await ApprovedChange(desk,id);
        var clicks = await Task.WhenAll(desk.Send(new(id,request.Id)),desk.Send(new(id,request.Id)));
        Assert.Single(clicks.Distinct());
        var job = (await desk.Read()).Visit(id);
        Assert.Equal("Applied",job.Change!.Outcome);
        Assert.Equal("Dee",job.Current.Technician);
        Assert.Equal(request.JobId,job.JobId);
        Assert.Equal(1L,await Sql("SELECT count(*) FROM technician_history WHERE operation_id IS NOT NULL"));
        Assert.Equal(6L,await Sql("SELECT count(*) FROM partner_job"));
    }

    [Fact]
    public async Task South31LostReplyRequiresTheExactReceipt()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-204";
        var request = await ApprovedChange(desk,id);
        var op = await desk.Send(new(id,request.Id));
        Assert.Equal("Checking",(await desk.Read()).Visit(id).Change!.Outcome);
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Recover(new(id,Guid.NewGuid())));
        await Sql("UPDATE partner_fixture SET fault='Offline'");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Recover(new(id,op)));
        Assert.Equal("Cam",(await desk.Read()).Visit(id).Current.Technician);
        await Sql("UPDATE partner_fixture SET fault='Ready'");
        await desk.Recover(new(id,op));
        await desk.Recover(new(id,op));
        var job = (await desk.Read()).Visit(id);
        Assert.Equal("Dee",job.Current.Technician);
        Assert.Equal(request.JobId,job.JobId);
        Assert.Single(job.Applied);
        Assert.Equal(1L,await Sql("SELECT count(*) FROM technician_receipt"));
        Assert.Equal(1L,await Sql("SELECT count(*) FROM technician_history WHERE operation_id IS NOT NULL"));
    }

    [Fact]
    public async Task South32OutageBlocksNewWorkButAllowsRecoveryAndNeedsExplicitResume()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var stale = await ApprovedChange(desk,"RG-S-203");
        var change = await ApprovedChange(desk,"RG-S-204");
        var id = await desk.Send(new(change.Reference,change.Id));
        for (int i=0;i<2;i++) await desk.Check(new(0,"Offline",true));
        Assert.Equal("Pilot",(await desk.Read()).Mode);
        await desk.Check(new(0,"Offline",true));
        Assert.Equal("Suspended",(await desk.Read()).Mode);
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Resume(new("Unverified")));
        await desk.Move(new("RG-S-202","GO",true));
        await desk.Recover(new(change.Reference,id));
        await desk.Check(new(0,"Healthy",true));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Propose(new("RG-S-203","Dee","Too soon")));
        await desk.Resume(new("Healthy probe and supervisor review"));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Send(new(stale.Reference,stale.Id)));
        var after = await desk.Read();
        Assert.Equal("Pilot",after.Mode);
        Assert.Equal("En route",after.Visit("RG-S-202").Status);
        Assert.Equal("Dee",after.Visit("RG-S-204").Current.Technician);
        Assert.Equal(1L,await Sql("SELECT count(*) FROM technician_receipt"));
        Assert.True((await host.Services.GetRequiredService<DispatchStore>().GateAsync(host.Services.GetRequiredService<DispatcherClient>())).Eligible);
    }

    [Fact]
    public async Task South32HistoryCannotStandInForAReceipt()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var proposal = await ApprovedChange(desk,"RG-S-204");
        var op = await desk.Send(new(proposal.Reference,proposal.Id));
        await desk.Check(new(0,"Healthy",true));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Repair(new(proposal.Reference)));
        await desk.Recover(new(proposal.Reference,op));
        Assert.Equal("Dee",(await desk.Read()).Visit(proposal.Reference).Current.Technician);
    }

    [Fact]
    public async Task South33LookupLinksToTheOriginalSend()
    {
        var collector = new Collector();
        using var tracing = OpenTelemetry.Sdk.CreateTracerProviderBuilder()
            .AddSource(BookingTelemetry.SourceName).AddAspNetCoreInstrumentation()
            .AddProcessor(new OpenTelemetry.SimpleActivityExportProcessor(collector)).Build();
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var review = await ApprovedChange(desk,"RG-S-204");
        var op = await desk.Send(new(review.Reference,review.Id));
        await desk.Recover(new(review.Reference,op));
        await desk.Move(new("RG-S-202","GO",false));
        await desk.Check(new(600,"Healthy"));
        await desk.Repair(new("RG-S-202"));
        await desk.Move(new("RG-S-203","GO",false));
        await desk.Move(new("RG-S-203","SITE",true));
        var spans = collector.Spans.ToArray();
        System.Diagnostics.Activity Span(string name) => Assert.Single(spans,x => x.OperationName == name);
        Assert.Equal(Span("south.notification.receive").SpanId, Span("south.notification.gap").ParentSpanId);
        Assert.Equal("RG-S-202",Span("south.history.page").GetTagItem("south.visit"));
        Assert.Equal("RG-S-204",Span("south.assignment.approve").GetTagItem("south.visit"));
        var send = Span("south.assignment.send");
        Assert.Equal(send.TraceId,Span("south.partner.decision").TraceId);
        var lookup = Span("south.assignment.lookup");
        Assert.Contains(lookup.Links,l => l.Context.TraceId == send.TraceId && l.Context.SpanId == send.SpanId);
        Assert.Equal(lookup.SpanId,Span("south.assignment.recovered").ParentSpanId);
        Assert.Equal(op.ToString(),Span("south.partner.decision").GetTagItem("south.operation"));
        Assert.DoesNotContain(spans.SelectMany(x => x.Tags),t => t.Value?.Contains("Shift relief") == true);
    }

    [Fact]
    public async Task South34BundleOmitsUnrelatedFieldsAndOperatorText()
    {
        await using var host = await SouthHost();
        var service = await StartVisits(host);
        const string id = "RG-S-202";
        await service.Move(new(id,"GO",false));
        await service.Check(new(600,"Healthy"));
        var issue = (await service.Read()).Visit(id).OpenCase!;
        await service.Claim(new(id,issue.Id),"Lee");
        await service.Note(new(id,issue.Id,"DUMMY_SECRET /synthetic/file"),"Lee");
        var bundle = await service.Bundle(id,issue.Id);
        var raw = string.Join("",bundle.Files.Values);
        Assert.Contains("Missing update",raw);
        Assert.Contains("En route",raw);
        Assert.Contains(id,raw);
        Assert.DoesNotContain("DUMMY_SECRET",raw);
        Assert.DoesNotContain("synthetic/file",raw);
        Assert.DoesNotContain("RG-S-203",raw);
        Assert.DoesNotContain("North",raw);
        await Assert.ThrowsAsync<RolloutConflict>(() => service.Bundle("RG-S-203",issue.Id));
    }

    [Fact]
    public async Task South35EqualCountSwapAndPartialReadBlockACompleteShift()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var clean = await desk.Shift("Healthy");
        Assert.Equal(3,clean.Expected);
        Assert.DoesNotContain(clean.Rows,r => r.Reference == "RG-S-201");
        Assert.True(clean.Clear);
        var swapped = await desk.Shift("Swap");
        Assert.Equal(clean.DistinctJobs,swapped.DistinctJobs);
        Assert.Equal(2,swapped.Exceptions);
        Assert.False(swapped.Clear);
        Assert.False((await desk.Shift("Partial")).Complete);
        var review = await ApprovedChange(desk,"RG-S-204");
        var op = await desk.Send(new("RG-S-204",review.Id));
        Assert.False((await desk.Shift("Healthy")).Clear);
        await desk.Recover(new("RG-S-204",op));
        Assert.True((await desk.Shift("Healthy")).Clear);
        await Sql("DELETE FROM technician_receipt");
        Assert.False((await desk.Shift("Healthy")).Clear);
    }

    [Fact]
    public async Task South36ContinueRequiresCurrentEvidenceButProtectionWorksOffline()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var report = await desk.Shift("Healthy");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.DecideShift(new("Continue","",report.Id)));
        await desk.Move(new("RG-S-202","GO",false));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.DecideShift(new("Continue","Stale",report.Id)));
        var blocked = await desk.Shift("Healthy");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.DecideShift(new("Continue","Not ready",blocked.Id)));
        await desk.Check(new(600,"Healthy"));
        await desk.Repair(new("RG-S-202"));
        var current = await desk.Shift("Healthy");
        await desk.DecideShift(new("Continue","Supervisor retested",current.Id));
        await Sql("UPDATE partner_fixture SET fault='Offline'");
        await desk.DecideShift(new("Hold","Partner unavailable",null));
        await desk.DecideShift(new("Rollback","Supervised changes only",null));
        await Sql("UPDATE partner_fixture SET fault='Ready'");
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.Propose(new("RG-S-203","Dee","Should fail")));
        var after = await desk.Shift("Healthy");
        Assert.Equal("Supervised",after.Mode);
        Assert.Equal(3,after.DistinctJobs);
        Assert.Equal(4L,await Sql("SELECT count(*) FROM technician_history"));
        await Assert.ThrowsAsync<RolloutConflict>(() => desk.DecideShift(new("Continue","Cannot undo rollback",after.Id)));
    }

    [Fact]
    public async Task South36HistoryQuarantineReleasesCheckpointAndDrainsNewerUpdates()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-202";
        await desk.Move(new(id,"TRAVEL",false));
        await desk.Check(new(600,"Healthy"));
        await desk.Repair(new(id));
        var map = await desk.PreviewMap("Extended");
        await desk.Accept(new(map.Id,"South","Checked the departure alias"));
        await desk.Enable(map.Id);
        await desk.Move(new(id,"SITE",true));
        await desk.Replay(id);
        var job = (await desk.Read()).Visit(id);
        Assert.Null(job.RepairThrough);
        Assert.Equal("On site",job.Status);
        Assert.Null(job.Issue);
        Assert.True((await desk.Shift("Healthy")).Clear);
    }

    [Fact]
    public async Task South36NotificationBeforeLookupCannotReplaceOrObstructReceipt()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        var proposal = await ApprovedChange(desk,"RG-S-204");
        var op = await desk.Send(new(proposal.Reference,proposal.Id));
        var client = host.Services.GetRequiredService<DispatcherClient>();
        var fact = await client.Field<FieldSnapshot>($"field/{proposal.JobId}");
        await desk.Notify(fact.Event!);
        Assert.False((await desk.Shift("Healthy")).Clear);
        await desk.Recover(new(proposal.Reference,op));
        var job = (await desk.Read()).Visit(proposal.Reference);
        Assert.Equal("Dee",job.Current.Technician);
        Assert.Single(job.Applied);
        Assert.True((await desk.Shift("Healthy")).Clear);
    }

    [Fact]
    public async Task South36CaseSnapshotIsStableAndSupportOmitsPrivateCodes()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-202";
        await desk.Check(new(0,"Offline",true));
        var incident = (await desk.Read()).Visit(id).OpenCase!;
        Assert.Contains("\"partner\":null",(await desk.Bundle(id,incident.Id)).Files["case.json"]);
        await desk.Check(new(0,"Healthy",true));
        var first = await desk.Bundle(id,incident.Id);
        await desk.Check(new(0,"Offline",true));
        await desk.Check(new(0,"Healthy",true));
        var e = await desk.Move(new(id,"GO",false));
        await desk.Notify(e with {Code = "DUMMY_SECRET"});
        Assert.DoesNotContain("DUMMY_SECRET",System.Text.Json.JsonSerializer.Serialize(await desk.Evidence(id)));
        Assert.Equal(first.Sha256,(await desk.Bundle(id,incident.Id)).Sha256);
    }

    [Fact]
    public async Task South36OlderReceiptCannotConcealANewerDeparture()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-204";
        var proposal = await ApprovedChange(desk,id);
        var op = await desk.Send(new(id,proposal.Id));
        await desk.Move(new(id,"GO",false));
        await desk.Check(new(600,"Healthy"));
        await desk.Recover(new(id,op));
        Assert.NotNull((await desk.Read()).Visit(id).OpenCase);
        Assert.Contains("Missing update",(await desk.Evidence(id)).Uncertainty);
        await desk.Repair(new(id));
        Assert.Equal("En route",(await desk.Read()).Visit(id).Status);
        Assert.True((await desk.Shift("Healthy")).Clear);
    }

    [Fact]
    public async Task South36ConflictAgainstAnObservedEventPreservesLastKnownState()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-202";
        var movement = await desk.Move(new(id,"GO",false));
        await desk.Check(new(600,"Healthy"));
        Assert.Equal("Conflict",await desk.Notify(movement with { Id = Guid.NewGuid() }));
        var job = (await desk.Read()).Visit(id);
        Assert.Equal(1,job.Current.Revision);
        Assert.NotNull(job.OpenCase);
        Assert.False(job.CanReview);
    }

    [Fact]
    public async Task South36AuthoritativeCheckRejectsConflictingBufferedRevision()
    {
        await using var host = await SouthHost();
        var desk = await StartVisits(host);
        const string id = "RG-S-202";
        var first = await desk.Move(new(id,"GO",false));
        var last = await desk.Move(new(id,"SITE",false));
        var conflicting = last with { Id = Guid.NewGuid() };
        await desk.Notify(conflicting);
        await desk.Check(new(600,"Healthy"));
        await desk.Notify(first);
        var job = (await desk.Read()).Visit(id);
        Assert.DoesNotContain(conflicting.Id,job.Applied);
        Assert.Contains(last,job.Conflicts);
        Assert.NotNull(job.OpenCase);
        Assert.False((await desk.Shift("Healthy")).Clear);
    }

    private sealed class SouthFixture(WebApplication host) : IAsyncDisposable
    {
        internal IServiceProvider Services => host.Services;

        public async ValueTask DisposeAsync()
        {
            // Wait for worker transactions to end before the test drops its schema.
            try { await host.StopAsync(); }
            finally { await host.DisposeAsync(); }
        }
    }

    private async Task<SouthFixture> SouthHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(source);
        builder.Services.AddSingleton<BookingStore>();
        builder.Services.AddSingleton<DispatchStore>();
        builder.Services.AddSingleton<DispatcherClient>();
        builder.Services.AddSingleton<SouthService>();
        builder.Services.AddHostedService<BookingWorker>();
        builder.Services.AddHostedService<DispatchWorker>();
        var host = builder.Build();
        host.MapDispatch();
        host.MapSouth();
        await host.StartAsync();
        return new SouthFixture(host);
    }
}

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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

    private async Task<SouthService> ActiveSouth(WebApplication host)
    {
        var desk = host.Services.GetRequiredService<SouthService>();
        await desk.Prepare();
        var map = await desk.PreviewMap("Standard");
        await desk.Accept(new(map.Id,"South","Supervisor log matches"));
        await desk.Enable(map.Id);
        return desk;
    }

    private async Task<WebApplication> SouthHost()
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
        return host;
    }
}

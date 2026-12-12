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

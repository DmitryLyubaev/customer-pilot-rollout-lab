using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;

public sealed partial class DispatchTests
{
    private sealed class Collector : BaseExporter<Activity>
    {
        internal readonly ConcurrentQueue<Activity> Spans = new();
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var item in batch) Spans.Enqueue(item);
            return ExportResult.Success;
        }
    }

    [Fact]
    public async Task LookupCannotRequeueAnInFlightSendEvenWhenTheDepotPauses()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(source);
        builder.Services.AddSingleton<DispatchStore>();
        builder.Services.AddSingleton<DispatcherClient>();
        await using var host = builder.Build();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Use(async (context, next) =>
        {
            if (context.Request.Method == "POST")
            {
                started.SetResult();
                await resume.Task;
            }
            await next();
        });
        host.MapDispatch();
        await host.StartAsync();
        var client = host.Services.GetRequiredService<DispatcherClient>();
        await ActivateNorth();
        var store = new DispatchStore(source);
        await Bookings.ReceiveAsync(new("rivergum","RG-N-101","race","CONFIRMED"));
        await Bookings.ProcessNextAsync();
        var sending = store.Deliver(client);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal("Sending", (await store.Bookings()).Single(row => row.Reference == "RG-N-101").State);
            await store.Pause(new("North"));
            await Assert.ThrowsAsync<RolloutConflict>(() => store.Lookup("RG-N-101",client));
        }
        finally
        {
            resume.SetResult();
            await sending;
        }
        Assert.Equal("Linked", await Sql("SELECT state FROM dispatch_intent"));
        Assert.Equal(1L,await Sql("SELECT count(*) FROM partner_request"));
    }

    [Fact]
    public async Task ExportedDispatchSpansConnectReceiptToPartnerAndLookup()
    {
        var collector = new Collector();
        using var tracing = Sdk.CreateTracerProviderBuilder().AddSource(BookingTelemetry.SourceName)
            .AddAspNetCoreInstrumentation().AddProcessor(new SimpleActivityExportProcessor(collector)).Build();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(source);
        builder.Services.AddSingleton<DispatchStore>();
        builder.Services.AddSingleton<DispatcherClient>();
        await using var host = builder.Build();
        host.MapDispatch();
        await host.StartAsync();
        var client = host.Services.GetRequiredService<DispatcherClient>();
        await ActivateNorth();
        var booking = Bookings;
        var dispatch = new DispatchStore(source);
        await booking.ReceiveAsync(new("rivergum", "RG-N-102", "trace", "CONFIRMED"));
        await booking.ProcessNextAsync();
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => dispatch.Deliver(client));
        await new DispatchStore(source).Lookup("RG-N-102", client);
        using var retry = await client.SendAsync("jobs/" + DispatchStore.ExternalKey("RG-N-102"),
            new("RG-N-102","North","BNE-N","2026-12-08 14:00"));
        Assert.True(retry.IsSuccessStatusCode);
        Assert.Equal(1L, await Sql("SELECT count(*) FROM partner_job"));
        var spans = collector.Spans.ToArray();
        Activity Span(string name) => Assert.Single(spans, a => a.OperationName == name);
        var receipt = Span("pilot.callback.receive");
        var processing = Span("pilot.callback.process");
        var confirmation = Span("pilot.dispatch.confirm");
        var send = Span("pilot.dispatch.send");
        var lookup = Span("pilot.dispatch.lookup");
        Assert.Equal(receipt.SpanId, processing.ParentSpanId);
        Assert.Equal(processing.SpanId, confirmation.ParentSpanId);
        Assert.Equal(confirmation.SpanId, send.ParentSpanId);
        Assert.Contains(lookup.Links, link => link.Context.SpanId == send.SpanId);
        Assert.Equal(lookup.SpanId, Span("pilot.dispatch.recovered").ParentSpanId);
        Assert.Contains(spans, span => span.Kind == ActivityKind.Server && span.TraceId == send.TraceId);
        Assert.Contains(spans, span => span.Kind == ActivityKind.Server && span.TraceId == lookup.TraceId);
    }
}

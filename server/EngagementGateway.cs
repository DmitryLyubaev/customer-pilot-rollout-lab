using System.Net.Http.Headers;

internal static class EngagementGateway
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(6) };

    internal static void MapReviewGateway(this WebApplication app, string? address)
    {
        if (!Uri.TryCreate(address,UriKind.Absolute,out var origin) || origin.Scheme != "http" || origin.Host != "127.0.0.1")
            return;
        app.MapMethods("/review-gateway/{**path}",["GET","POST"],async (HttpContext context, string path) =>
        {
            var destination = new UriBuilder(origin) { Path = "/" + path, Query = context.Request.QueryString.Value };
            using var call = new HttpRequestMessage(new HttpMethod(context.Request.Method),destination.Uri);
            if (context.Request.Headers.TryGetValue("X-Review-Actor",out var actor))
                call.Headers.TryAddWithoutValidation("X-Review-Actor",actor.ToString());
            if (HttpMethods.IsPost(context.Request.Method))
            {
                call.Content = new StreamContent(context.Request.Body);
                call.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }
            try
            {
                using var response = await Client.SendAsync(call,HttpCompletionOption.ResponseHeadersRead,context.RequestAborted);
                context.Response.StatusCode = (int)response.StatusCode;
                context.Response.ContentType = "application/json";
                context.Response.Headers.CacheControl = "no-store";
                await response.Content.CopyToAsync(context.Response.Body,context.RequestAborted);
            }
            catch (Exception error) when (!context.Response.HasStarted &&
                error is HttpRequestException or OperationCanceledException)
            {
                context.Response.StatusCode = 503;
                await context.Response.WriteAsJsonAsync(new
                    { code="worker_unavailable", error="Review Worker unavailable. Keep report release on hold.", releaseBlocked=true });
            }
        });
    }
}

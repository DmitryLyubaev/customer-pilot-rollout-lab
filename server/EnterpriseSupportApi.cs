using System.Net.Http.Json;
using System.Text.Json;

internal sealed record SupportReport(string Report);

internal static partial class EnterpriseApi
{
    private static readonly HttpClient SupportClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false
    }) { Timeout = TimeSpan.FromSeconds(12) };

    private static async Task<IResult> AskSupport(string unit, HttpContext context, string operation, SupportReport input)
    {
        var actor = Actor(unit, context);
        if (string.IsNullOrWhiteSpace(input.Report) || input.Report.Trim().Length < 3 || input.Report.Length > 500)
            throw new EngagementError("report_required", "Describe one synthetic case in 3 to 500 characters.", 400);
        var token = Environment.GetEnvironmentVariable("PILOT_SUPPORT_TOKEN");
        if (string.IsNullOrEmpty(token) ||
            !int.TryParse(Environment.GetEnvironmentVariable("PILOT_SUPPORT_PORT"), out var port) || port is < 1024 or > 65535)
            throw new EngagementError("support_unavailable", "Start the local support service to draft an investigation.", 503);
        try
        {
            var endpoint = new Uri($"http://127.0.0.1:{port}/{operation}");
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(new { unit, actor = actor.Id, report = input.Report })
            };
            request.Headers.Add("X-Lab-Support", token);
            using var response = await SupportClient.SendAsync(request, context.RequestAborted);
            if (!response.IsSuccessStatusCode)
                throw new EngagementError("support_unavailable", "The local support service could not read this report.", 503);
            var payload = await response.Content.ReadFromJsonAsync<JsonElement>(context.RequestAborted);
            return Results.Json(payload);
        }
        catch (HttpRequestException)
        {
            throw new EngagementError("support_unavailable", "Local support evidence is unavailable. Keep the release hold.", 503);
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            throw new EngagementError("support_unavailable", "Local support timed out. Keep the release hold.", 503);
        }
    }
}

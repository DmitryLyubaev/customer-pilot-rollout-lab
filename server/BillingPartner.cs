using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal sealed record PreviewIdentity(string Provider, string Visit, string Payer, string Currency);
internal sealed record PreviewLine(string Visit, int Cents);
internal sealed record PreviewRequest(PreviewIdentity[] Orders, PreviewLine[] Lines, string Mode);
internal sealed record InvoiceLine(string Provider, string Visit, string Payer, string Currency, int Cents);
internal sealed record BillingRegistry(InvoiceReceipt[] Receipts, int IssueRequests);
internal sealed record InvoiceReceipt(string InvoiceId, Guid Operation, InvoiceLine Line, int Revision, string Mapping);

internal sealed class BillingPartner(Uri address, string scope) : IDisposable
{
    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(4) };

    internal Task<InvoiceLine[]> Preview(PreviewRequest preview) => Send<InvoiceLine[]>("preview", preview);
    internal Task<BillingRegistry> Register(string provider) => Send<BillingRegistry>($"providers/{provider}/register");

    internal Task<InvoiceReceipt> Issue(InvoiceOrder order, bool loseReply) =>
        Send<InvoiceReceipt>($"providers/{order.Line.Provider}/issue",order,sign:true,loseReply:loseReply);
    internal Task<InvoiceReceipt> Lookup(string provider, Guid operation, string? drill) =>
        Send<InvoiceReceipt>($"providers/{provider}/receipts/{operation}?drill={Uri.EscapeDataString(drill ?? "")}");

    private async Task<T> Send<T>(string path, object? payload = null, bool sign = false, bool loseReply = false)
    {
        using var request = new HttpRequestMessage(payload == null ? HttpMethod.Get : HttpMethod.Post,
            new Uri(address, $"/runs/{scope}/{path}"));
        if (payload != null)
        {
            var json = JsonSerializer.Serialize(payload,new JsonSerializerOptions(JsonSerializerDefaults.Web));
            request.Content = new StringContent(json,Encoding.UTF8,"application/json");
            if (sign)
            {
                var key = Environment.GetEnvironmentVariable("BILLING_SIM_KEY") ?? "local-fictional-billing-simulator";
                var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key),Encoding.UTF8.GetBytes(scope + "\n" + json));
                request.Headers.Add("X-Billing-Signature",Convert.ToHexStringLower(signature));
            }
            if (loseReply) request.Headers.Add("X-Billing-Drill","LoseReply");
        }
        if (Activity.Current?.Id is { } traceparent)
            request.Headers.TryAddWithoutValidation("traceparent",traceparent);
        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new JsonException("Empty billing response");
    }

    public void Dispose() => http.Dispose();
}

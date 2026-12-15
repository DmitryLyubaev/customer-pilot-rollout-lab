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

    private async Task<T> Send<T>(string path, object? payload = null)
    {
        using var request = new HttpRequestMessage(payload == null ? HttpMethod.Get : HttpMethod.Post,
            new Uri(address, $"/runs/{scope}/{path}"));
        if (payload != null) request.Content = JsonContent.Create(payload);
        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new JsonException("Empty billing response");
    }

    public void Dispose() => http.Dispose();
}

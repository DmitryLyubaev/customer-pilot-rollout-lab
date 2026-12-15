using System.Diagnostics;

internal sealed partial class BillingDesk
{
    internal Task<PilotStatus> Status(string provider)
    {
        RequireProvider(provider);
        return store.Status(provider);
    }

    internal async Task<InvoiceAttempt> Issue(string provider, SelectInvoice input)
    {
        using var send = BookingTelemetry.Source.StartActivity("billing.invoice.issue", ActivityKind.Client);
        var report = await Compare(provider,"identity");
        var (attempt,fresh) = await store.BeginIssue(provider,input,report,() => Register(provider),send);
        if (!fresh) return attempt;
        try
        {
            var receipt = await partner.Issue(attempt.Order,input.LoseReply);
            await store.VerifyReceipt(provider,attempt,receipt);
            return (await store.Status(provider)).Attempts.Single(a => a.Operation == attempt.Operation);
        }
        catch (Exception error) when (PartnerUnavailable(error) || error is RolloutConflict)
        {
            send?.SetStatus(ActivityStatusCode.Error,"Receipt unverified");
            return attempt;
        }
    }

    internal async Task<InvoiceReceipt> Lookup(string provider, FindInvoice input)
    {
        var status = await Status(provider);
        var attempt = status.Attempts.SingleOrDefault(a => a.Order.Line.Visit == input.Visit && a.Operation == input.Operation)
            ?? throw new RolloutConflict("Select the original invoice operation for this provider.");
        if (attempt.Receipt != null) return attempt.Receipt;
        if (input.Drill is not (null or "Unavailable" or "Mismatch"))
            throw new RolloutConflict("Select a supported receipt exercise.");
        using var lookup = BookingTelemetry.StartLinked("billing.invoice.lookup",attempt.Traceparent);
        lookup?.SetTag("billing.operation",attempt.Operation.ToString());
        lookup?.SetTag("billing.provider",provider);
        try
        {
            var receipt = await partner.Lookup(provider,input.Operation,input.Drill);
            var verified = await store.VerifyReceipt(provider,attempt,receipt);
            using var recovered = BookingTelemetry.Source.StartActivity("billing.invoice.recovered");
            recovered?.SetTag("billing.operation",attempt.Operation.ToString());
            return verified;
        }
        catch (Exception error) when (PartnerUnavailable(error))
        {
            lookup?.SetStatus(ActivityStatusCode.Error,"Receipt unavailable");
            throw new RolloutConflict("Receipt status is unknown. Retain the hold and retry lookup.");
        }
    }
}

internal sealed record BillingExplanation(string Provider, string Visit, string Outcome, Guid? Operation,
    string? InvoiceId, DateTimeOffset? LastConfirmedAt, string Basis, string NextStep);

internal sealed partial class BillingDesk
{
    internal async Task<BillingExplanation> Explain(string provider, string visit)
    {
        RequireProvider(provider);
        var order = (await store.Orders(provider)).SingleOrDefault(row => row.Visit == visit)
            ?? throw new RolloutConflict("Choose a known visit in the requested provider.");
        var attempt = (await store.Status(provider)).Attempts.SingleOrDefault(row => row.Order.Line.Visit == visit);
        if (attempt?.Receipt is { } receipt)
            return new(provider,visit,"Verified",receipt.Operation,receipt.InvoiceId,attempt.VerifiedAt,
                "Matched the original partner receipt to the exact order.","Retest the same invoice and reconcile the day.");
        if (attempt != null)
            return new(provider,visit,"Unknown",attempt.Operation,null,attempt.OpenedAt,
                "The portal saved an intent and lacks a verified receipt.","Keep the hold and look up the original operation only.");
        return new(provider,visit,order.Warranty ? "Excluded" : "No intent",null,null,null,"Approved work order r" + order.Revision,
            order.Warranty ? "Exclude the warranty visit from invoicing." : "Compare current evidence before supervisor review.");
    }
}

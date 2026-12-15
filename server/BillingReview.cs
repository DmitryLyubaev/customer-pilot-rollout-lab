internal sealed partial class BillingDesk
{
    internal async Task<InvoiceApproval> Approve(string provider, ReviewInvoice input)
    {
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 160)
            throw new RolloutConflict("Give a short reason for the reviewed invoice.");
        var report = await Compare(provider,"identity");
        var order = report.Rows.SingleOrDefault(row => row.Visit == input.Visit)?.Expected;
        if (!report.Clear || report.Evidence != input.Evidence || order is not { Warranty: false, Depot: "South" })
            throw new RolloutConflict("Compare again and select an eligible South work order.");
        return await store.SaveApproval(order, report.Evidence, input.Reason);
    }

    internal async Task<bool> Activate(string provider, SelectInvoice input)
    {
        var report = await Compare(provider,"identity");
        return await store.Activate(provider,input,report);
    }
}

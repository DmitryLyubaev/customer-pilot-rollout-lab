internal sealed record BillingReadiness(string Provider, string Decision, int Visits, int Invoices, int WarrantyExcluded,
    long NetCents, int DuplicateReceipts, int OpenDiscrepancies, string[] Reasons,
    BillingRegistry? Register, BillingDecision[] History)
{
    public string Evidence => BillingComparison.Digest(new { Provider, Decision, NetCents, Receipts = Register?.Receipts, Reasons });
}

internal sealed partial class BillingDesk
{
    internal async Task<BillingReadiness> Readiness(string provider)
    {
        var pilot = await Status(provider);
        var orders = await store.Orders(provider);
        var issues = new List<string>();
        var expected = orders.Where(row => !row.Warranty).ToArray();
        BillingRegistry? partnerRegister = null;
        var duplicates = 0;
        var exclusions = 0;
        try
        {
            var preview = await Compare(provider,"identity");
            issues.AddRange(preview.Rows.Where(row => row.Hold).Select(row => row.Visit + " · " + row.Reason));
            partnerRegister = await Register(provider);
            var receipts = partnerRegister.Receipts;
            duplicates = receipts.Length - receipts.Select(receipt => receipt.Line.Visit).Distinct().Count();
            exclusions = orders.Count(order => order.Warranty && receipts.All(r => r.Line.Visit != order.Visit));

            foreach (var order in expected)
            {
                var seen = receipts.Where(r => r.Line.Visit == order.Visit).ToArray();
                if (seen.Length != 1 || seen[0].Line != BillingComparison.ExpectedLine(order) ||
                    seen[0].Revision != order.Revision || seen[0].Mapping != order.Mapping ||
                    !pilot.Attempts.Any(a => a.State == "Verified" && a.Receipt == seen[0]))
                    issues.Add(order.Visit + " · Verify the original invoice for this approved work order");
            }
            issues.AddRange(receipts.Select(r => r.Line.Visit).Distinct()
                .Where(visit => expected.All(order => order.Visit != visit))
                .Select(visit => visit + " · Unexpected invoice in partner register"));
            if (duplicates > 0) issues.Add("Multiple partner receipts for the same visit");
        }
        catch (RolloutConflict error) { issues.Add(error.Message); }

        if (expected.Length == 0) issues.Add("No reviewed billable population");
        var open = issues.Count;
        if (pilot.Control.Paused) issues.Add("New invoice issues are paused");
        var receiptsCount = partnerRegister?.Receipts.Length ?? 0;
        var amount = partnerRegister?.Receipts.Sum(r => (long)r.Line.Cents) ?? 0;
        return new(provider,issues.Count == 0 ? "GO" : "HOLD",orders.Count,receiptsCount,exclusions,amount,
            duplicates,open,issues.ToArray(),partnerRegister,pilot.Decisions);
    }
}

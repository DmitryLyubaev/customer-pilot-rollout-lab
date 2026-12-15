internal sealed record SyntheticVisit(int Ordinal, WorkOrder Order, bool ExpectedHold);
internal sealed record BillingDataset(SyntheticVisit[] Visits, InvoiceLine[] Preview)
{
    internal const int Count = 10_000;
    internal const int Seed = 3760;
    internal static readonly CompletionEvidence Complete = new(true,Guid.Empty,4,"Synthetic completion fixture");

    internal static BillingDataset Create()
    {
        var visits = new SyntheticVisit[Count];
        var preview = new List<InvoiceLine>(Count);
        var random = new Random(Seed);
        for (var index = 0; index < Count; index++)
        {
            var slot = index % 1000;
            var provider = index < Count / 2 ? "rivergum" : "wattle";
            var warranty = slot is 30 or 31;
            var cents = slot switch
            {
                10 => 12000,
                11 => 8000,
                20 or 21 => 10000,
                30 or 31 => 0,
                _ => random.Next(1000,25001)
            };
            var visit = "BATCH-" + (index % (Count / 2)).ToString("D5");
            var order = new WorkOrder(provider,visit,"South",warranty ? "Warranty" : $"P-{index % 37:D2}",
                cents,"AUD",1,provider + "-1",warranty);

            // These labels come from the injected defects, independently of the comparison result.
            visits[index] = new(index+1,order,slot is 10 or 11 or 20 or 21 or 31);
            var nominal = new InvoiceLine(provider,visit,order.Payer,"AUD",cents);
            switch (slot)
            {
                case 10: preview.Add(nominal with { Cents=8000 }); break;
                case 11: preview.Add(nominal with { Cents=12000 }); break;
                case 20 or 30: break;
                case 21: preview.Add(nominal); preview.Add(nominal); break;
                default: preview.Add(nominal); break;
            }
        }
        preview.Reverse();
        return new(visits,preview.ToArray());
    }
}

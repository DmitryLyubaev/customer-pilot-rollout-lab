using System.Diagnostics;
using System.Runtime.InteropServices;

internal sealed record ComparisonScore(int Caught, int Missed, int FalseHolds, int Flagged, double ElapsedMilliseconds, double VisitsPerSecond);
internal sealed record BillingBenchmark(int Seed, int Visits, int PreviewRows, int WarrantyVisits, long ExpectedCents,
    long ObservedCents, string Machine, ComparisonScore TotalsOnly, ComparisonScore FullScan, ComparisonScore Indexed)
{
    internal static BillingBenchmark Run()
    {
        var dataset = BillingDataset.Create();
        var expected = dataset.Visits.Sum(visit => (long)visit.Order.Cents);
        var observed = dataset.Preview.Sum(row => (long)row.Cents);

        bool[] Totals() {
            var hold = dataset.Visits.Sum(visit => (long)visit.Order.Cents) != dataset.Preview.Sum(row => (long)row.Cents);
            return Enumerable.Repeat(hold,dataset.Visits.Length).ToArray();
        }
        bool[] FullScan() => dataset.Visits.Select(visit => BillingComparison.CompareRow(visit.Order,
            dataset.Preview.Where(row => row.Provider == visit.Order.Provider && row.Visit == visit.Order.Visit).ToArray(),
            BillingDataset.Complete).Hold).ToArray();
        bool[] Indexed() {
            var index = dataset.Preview.ToLookup(row => (row.Provider,row.Visit));
            return dataset.Visits.Select(visit => BillingComparison.CompareRow(visit.Order,
                index[(visit.Order.Provider,visit.Order.Visit)].ToArray(),BillingDataset.Complete).Hold).ToArray();
        }

        ComparisonScore Measure(Func<bool[]> compare)
        {
            // Keep fixture construction and oracle scoring outside the timed comparison.
            _ = compare();
            var watch = Stopwatch.StartNew();
            var result = compare();
            watch.Stop();
            var caught = dataset.Visits.Where((visit,index) => visit.ExpectedHold && result[index]).Count();
            var missed = dataset.Visits.Where((visit,index) => visit.ExpectedHold && !result[index]).Count();
            var falseHolds = dataset.Visits.Where((visit,index) => !visit.ExpectedHold && result[index]).Count();
            return new(caught,missed,falseHolds,result.Count(held => held),watch.Elapsed.TotalMilliseconds,
                dataset.Visits.Length / Math.Max(watch.Elapsed.TotalSeconds,0.000001));
        }

        return new(BillingDataset.Seed,dataset.Visits.Length,dataset.Preview.Length,dataset.Visits.Count(v => v.Order.Warranty),
            expected,observed,$"{RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} logical CPUs, .NET {Environment.Version}",
            Measure(Totals),Measure(FullScan),Measure(Indexed));
    }
}

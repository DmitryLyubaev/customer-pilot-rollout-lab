using System.Security.Cryptography;
using System.Text.Json;

internal sealed record BillingRow(string Provider, string Visit, WorkOrder? Expected, InvoiceLine[] Observed,
    CompletionEvidence? Completion, bool Hold, string Reason);
internal sealed record BillingReport(string Evidence, long ExpectedCents, long ObservedCents, BillingRow[] Rows)
{
    public bool TotalsMatch => ExpectedCents == ObservedCents;
    public bool Clear => Rows.Length > 0 && Rows.All(row => !row.Hold);
}

internal static class BillingComparison
{
    internal static InvoiceLine ExpectedLine(WorkOrder order) =>
        new(order.Provider, order.Visit, order.Payer, order.Currency, order.Cents);

    internal static BillingReport Compare(IReadOnlyList<WorkOrder> expected, IReadOnlyList<InvoiceLine> observed,
        IReadOnlyDictionary<string,CompletionEvidence> completion)
    {
        var byVisit = observed.ToLookup(row => (row.Provider, row.Visit));
        var expectedKeys = expected.Select(order => (order.Provider, order.Visit)).ToHashSet();
        var rows = expected.Select(order => CompareRow(order, byVisit[(order.Provider, order.Visit)].ToArray(),
            completion.GetValueOrDefault(order.Visit))).ToList();
        rows.AddRange(byVisit.Where(group => !expectedKeys.Contains(group.Key))
            .OrderBy(group => group.Key.Provider, StringComparer.Ordinal).ThenBy(group => group.Key.Visit, StringComparer.Ordinal)
            .Select(group => new BillingRow(group.Key.Provider, group.Key.Visit, null, group.ToArray(), null, true, "Unexpected partner row")));
        return new(Digest(rows), expected.Sum(order => (long)order.Cents), observed.Sum(line => (long)line.Cents), rows.ToArray());
    }

    internal static BillingRow CompareRow(WorkOrder order, InvoiceLine[] lines, CompletionEvidence? evidence)
    {
        var error = lines.Length switch
        {
            > 0 when order.Warranty => "Warranty invoice forbidden, including A$0",
            0 when !order.Warranty => "Missing partner row",
            > 1 => "Duplicate partner rows",
            1 when lines[0] != ExpectedLine(order) => "Payer, currency or amount differs",
            _ when evidence?.Ready != true => evidence?.Reason ?? "Completion evidence unavailable",
            _ => null
        };
        return new(order.Provider, order.Visit, order, lines, evidence, error != null,
            error ?? (order.Warranty ? "Warranty excluded from customer release" : "Matches approved work order"));
    }

    internal static string Digest<T>(T input) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
}

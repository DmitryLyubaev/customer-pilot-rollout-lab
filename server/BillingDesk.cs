using System.Text.Json;

internal sealed partial class BillingDesk(BillingStore store, BillingCompletion completion, BillingPartner partner)
{
    internal async Task<BillingReport> Compare(string provider, string mode)
    {
        RequireProvider(provider);
        if (mode is not ("identity" or "positional" or "warranty"))
            throw new RolloutConflict("Select the corrected or faulty preview.");
        var orders = await store.Orders(provider);
        if (orders.Count == 0) throw new RolloutConflict("Prepare the completed visits first.");
        var evidence = new Dictionary<string, CompletionEvidence>();
        foreach (var order in orders)
            evidence.Add(order.Visit, await completion.Read(order, BillingFixture.DispatchReference(order)));

        var identities = orders.Where(order => mode == "warranty" || !order.Warranty)
            .Select(order => new PreviewIdentity(order.Provider, order.Visit, order.Payer, order.Currency)).ToArray();
        var lines = SourceLines().Where(line => identities.Any(id => id.Visit == line.Visit)).ToArray();
        try
        {
            return BillingComparison.Compare(orders, await partner.Preview(new(identities, lines, mode == "warranty" ? "identity" : mode)), evidence);
        }
        catch (Exception error) when (PartnerUnavailable(error))
        {
            throw new RolloutConflict("Partner preview unavailable. Hold release and check the simulator.");
        }
    }

    // Independent service lines from the simulated billing import arrive in a different order.
    private static PreviewLine[] SourceLines() => [new("FIN-102",8000), new("FIN-101",12000), new("FIN-103",0)];

    internal static bool PartnerUnavailable(Exception error) =>
        error is HttpRequestException or TaskCanceledException or JsonException;

    internal static void RequireProvider(string provider)
    {
        if (provider != BillingFixture.Primary) throw new RolloutConflict("Unknown billing provider.");
    }

    internal async Task<BillingRegistry> Register(string provider)
    {
        RequireProvider(provider);
        try { return await partner.Register(provider); }
        catch (Exception error) when (PartnerUnavailable(error))
        {
            throw new RolloutConflict("Partner register unavailable. Receipt status is unknown.");
        }
    }
}

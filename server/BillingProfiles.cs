using System.Text.Json;

internal sealed record MappingFields(string Visit, string Payer, string Cents, string Kind, string Revision, string Approved);
internal sealed record BillingProfile(string Provider, string Mapping, string DispatchPrefix, MappingFields Fields,
    string WarrantyCode, JsonElement[] Source, PreviewLine[] PreviewLines)
{
    internal WorkOrder[] Orders() => Source.Select(Map).ToArray();
    internal string DispatchReference(string visit) => DispatchPrefix + visit;

    internal WorkOrder Map(JsonElement row)
    {
        try
        {
            if (!row.GetProperty(Fields.Approved).GetBoolean())
                throw new RolloutConflict("Work order held. The source has not approved it.");
            return new(Provider,row.GetProperty(Fields.Visit).GetString() ?? "", "South",
                row.GetProperty(Fields.Payer).GetString() ?? "",row.GetProperty(Fields.Cents).GetInt32(),"AUD",
                row.GetProperty(Fields.Revision).GetInt32(),Mapping,row.GetProperty(Fields.Kind).GetString() == WarrantyCode);
        }
        catch (Exception error) when (error is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new RolloutConflict("Work order held. The source row does not match the approved mapping.");
        }
    }
}

internal static class BillingProfiles
{
    private static readonly Dictionary<string,BillingProfile> Profiles = Load();
    private static readonly HashSet<string> DispatchRefs = Profiles.Values.SelectMany(profile =>
        profile.Orders().Select(order => profile.DispatchReference(order.Visit))).ToHashSet(StringComparer.Ordinal);

    internal static BillingProfile Get(string provider) =>
        Profiles.GetValueOrDefault(provider) ?? throw new RolloutConflict("Unknown billing provider.");

    internal static bool IsFixtureReference(string reference) => DispatchRefs.Contains(reference);

    private static Dictionary<string,BillingProfile> Load()
    {
        using var dist = typeof(BillingProfiles).Assembly.GetManifestResourceStream("PilotRollout.BillingProfiles")
            ?? throw new InvalidOperationException("Billing provider fixtures missing");
        return JsonSerializer.Deserialize<BillingProfile[]>(dist,new JsonSerializerOptions(JsonSerializerDefaults.Web))!
            .ToDictionary(profile => profile.Provider,StringComparer.Ordinal);
    }
}

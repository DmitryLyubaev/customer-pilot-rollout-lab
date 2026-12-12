internal sealed record MapInput(string Name);
internal sealed record FieldContract(string Id);
internal sealed record ShadowRow(string Code, string Expected, string Proposed, string Impact);
internal sealed record FieldMap(Guid Id, string Name, string Contract, string Depot, ShadowRow[] Rows)
{
    public bool Passed => Contract == "field-1" && Rows.All(r => r.Expected == r.Proposed);
    internal string? Translate(string code) => Rows.SingleOrDefault(r => r.Code == code)?.Proposed;
}

internal sealed partial class SouthState
{
    public FieldMap? Candidate { get; set; }
    public List<FieldMap> Previews { get; set; } = [];
}

internal sealed partial class SouthService
{
    internal Task<FieldMap> PreviewMap(string name) => Change(async s =>
    {
        if (!s.Ready || name is not ("Swapped" or "Standard" or "Extended"))
            throw new RolloutConflict("Select a South mapping.");
        var contract = await partner.Field<FieldContract>("field/contract");
        var dictionary = new Dictionary<string,string> {
            ["SET"] = name == "Swapped" ? "En route" : "Assigned",
            ["GO"] = name == "Swapped" ? "Assigned" : "En route",
            ["SITE"] = "On site", ["DONE"] = "Completed"
        };
        // Independently recorded by the simulated supervisor during shadow operation.
        ShadowRow Compare(string code, string expected, string risk) =>
            new(code, expected, dictionary[code], dictionary[code] == expected ? "Match" : risk);
        ShadowRow[] rows = [
            Compare("SET","Assigned","A waiting technician appears to be travelling."),
            Compare("GO","En route","A second technician could be sent."),
            Compare("SITE","On site","The customer may be asked to wait unnecessarily."),
            Compare("DONE","Completed","A closed visit could be reopened.")
        ];
        if (name == "Extended")
        {
            dictionary["TRAVEL"] = "En route";
            rows = [..rows, Compare("TRAVEL","En route","A travelling technician appears idle.")];
        }
        var preview = new FieldMap(Guid.NewGuid(),name,contract.Id,"South",rows);
        s.Previews.Add(preview);
        return s.Candidate = preview;
    });
}

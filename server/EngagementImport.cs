using System.Globalization;
using Microsoft.VisualBasic.FileIO;

internal static class EngagementImport
{
    private static readonly string[] Headers = ["engagement","source","owner","due","legacyStatus","openTasks"];
    private static readonly Dictionary<string,string> Labels = new()
        { ["cash"]="Cash review", ["reconciliation"]="Bank reconciliation", ["fees"]="Fee review" };

    internal static string Fixture(string team)
    {
        var owner = team == "wattle" ? "Wattle preparer" : "Banksia preparer";
        return $"""
            engagement,source,owner,due,legacyStatus,openTasks
            WL-042,SRC-042,{owner},2027-01-12T09:30:00Z,approved,cash|reconciliation|fees
            WL-043,SRC-043,{owner},2027-01-13T09:00:00Z,open,cash
            WL-099,SRC-099,,2027-01-13T09:00:00Z,open,cash
            """;
    }

    internal static ImportReconciliation Apply(EngagementWorkspace workspace, ImportEngagements input)
    {
        if (string.IsNullOrWhiteSpace(input.Csv) || input.Csv.Length > 32_000)
            throw new RolloutConflict("Choose a synthetic CSV under 32,000 characters.");
        using var parser = new TextFieldParser(new StringReader(input.Csv)) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        if (parser.ReadFields() is not { } header || !header.SequenceEqual(Headers))
            throw new RolloutConflict("Use the published engagement CSV headers.");
        var rows = new List<(int Number,EngagementCase Case)>();
        var holds = new List<ImportHold>();
        var processed = 0;
        while (!parser.EndOfData)
        {
            var number = (int)parser.LineNumber;
            processed++;
            try
            {
                var fields = parser.ReadFields();
                if (fields is not { Length: 6 } || Parse(fields) is not {} row)
                    holds.Add(new(number,fields?.ElementAtOrDefault(1) ?? "", "Missing or ambiguous owner, date, task or source identity."));
                else rows.Add((number,row));
            }
            catch (MalformedLineException) { holds.Add(new(number,"","Malformed CSV row.")); }
        }
        var created = 0;
        var unchanged = 0;
        foreach (var (number,row) in rows)
        {
            var existingMatches = workspace.Cases.Where(c => c.Id == row.Id || c.Source == row.Source).ToArray();
            var existing = existingMatches.FirstOrDefault();
            if (existingMatches.Length > 1 || rows.Count(r => r.Case.Id == row.Id || r.Case.Source == row.Source) > 1 ||
                existing != null && (existing.Id != row.Id || existing.Source != row.Source || existing.Owner != row.Owner ||
                existing.Due != row.Due || existing.LegacyStatus != row.LegacyStatus ||
                !existing.Tasks.Select(t => t.Id).SequenceEqual(row.Tasks.Select(t => t.Id))))
                holds.Add(new(number,row.Source,"Source identity conflicts with another row or an existing engagement."));
            else if (existing != null) unchanged++;
            else
            {
                created++;
                if (!input.DryRun) workspace.Cases.Add(row);
            }
        }
        return new(processed,created+unchanged,created,unchanged,holds.OrderBy(h => h.Row).ToArray(),input.DryRun);
    }

    internal static bool StableId(string? value) => value is { Length: > 0 and <= 48 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static EngagementCase? Parse(string[] fields)
    {
        var tasks = fields[5].Split('|');
        if (!StableId(fields[0]) || !StableId(fields[1]) ||
            string.IsNullOrWhiteSpace(fields[2]) || fields[2].Length > 60 ||
            !DateTimeOffset.TryParseExact(fields[3],"yyyy-MM-ddTHH:mm:ss'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,out var due) ||
            fields[4] is not ("approved" or "open") ||
            tasks.Distinct().Count() != tasks.Length || tasks.Any(t => !Labels.ContainsKey(t))) return null;
        return new() { Id=fields[0],Source=fields[1],Owner=fields[2],Due=due,LegacyStatus=fields[4],
            Tasks=tasks.Select(id => new EngagementTask { Id=id,Label=Labels[id],Dependencies=[id=="fees" ? "F" : "B"] }).ToList() };
    }
}

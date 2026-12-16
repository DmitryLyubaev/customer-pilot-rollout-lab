using System.Globalization;

internal sealed record LegacySourceRow(string Reference, string Alternate, string Source, string OwnerCode,
    string Date, string Gross, string Forecast, string Status, bool FeePresent);
internal sealed record MappingCode(string Code, string Value);
internal sealed record EnterpriseMapping(int Revision, string IdColumn, string AmountColumn, string DatePattern,
    MappingCode[] Owners, MappingCode[] Statuses);
internal sealed record MappedSource(string Id, string Source, string Owner, DateTimeOffset Due, long Cents,
    string Status, bool FeePresent);
internal sealed record MappingHold(string Source, string Code, string Reason);
internal sealed record MappingPreview(int Input, int Accepted, int Repeated, MappedSource[] Rows, MappingHold[] Holds);

internal sealed partial class EnterpriseState
{
    public List<LegacySourceRow> Source { get; init; } = [];
    public List<EnterpriseMapping> Mappings { get; init; } =
        [new(1, "reference", "gross", "yyyy-MM-dd", [new("TEAM", "Unit preparer")],
            [new("OK", "approved"), new("OPEN", "open")])];
    public EnterpriseMapping Mapping => Mappings[^1];
}

internal sealed partial class EnterpriseStore
{
    private static EnterpriseState Scope(string unit, EnterpriseState? original)
    {
        var state = original ?? new();
        if (state.Source.Count != 0) return state;
        for (var number = 42; number < 54; number++)
        {
            var gross = number switch { 42 => "120.00", 43 => "80.00", _ => "25.00" };
            var forecast = number switch { 42 => "100.00", 43 => "100.00", _ => gross };
            state.Source.Add(new($"KR-{number:D3}", $"ALT-{number:D3}", $"KS-{number:D3}",
                unit == "harbour" && number == 52 ? "AMB" : "TEAM", "2027-01-12",
                gross, forecast, number == 42 ? "OK" : "OPEN", unit != "ridge" || number != 42));
        }
        if (unit == "harbour") state.Source[^1] = state.Source[0];
        return state;
    }

    internal Task<EnterpriseMapping> SaveMapping(string unit, EnterpriseMapping input) =>
        Change(unit, (_, state) =>
        {
            if (input.Revision != state.Mapping.Revision)
                throw new EngagementError("stale_mapping", "Review the current mapping.");
            if (input.IdColumn is not ("reference" or "alternate") || input.AmountColumn is not ("gross" or "forecast") ||
                input.DatePattern is not ("yyyy-MM-dd" or "dd/MM/yyyy") || InvalidCodes(input.Owners, false) ||
                InvalidCodes(input.Statuses, true))
                throw new EngagementError("ambiguous_mapping", "Use supported columns and unique, valid owner and status codes.", 400);
            var next = input with { Revision = input.Revision + 1 };
            state.Mappings.Add(next);
            return next;
        });

    private static bool InvalidCodes(MappingCode[]? codes, bool statuses) =>
        codes is not { Length: > 0 and <= 20 } || codes.Any(code =>
            code is null || !EngagementImport.StableId(code.Code) || string.IsNullOrWhiteSpace(code.Value) ||
            code.Value.Length > 60 || statuses && code.Value is not ("approved" or "open")) ||
        codes.Select(code => code.Code).Distinct(StringComparer.Ordinal).Count() != codes.Length;

    internal async Task<MappingPreview> PreviewMapping(string unit) => Map(await Read(unit));

    internal Task<ImportReconciliation> ImportMapped(string unit) =>
        Change(unit, (workspace, state) => ApplyMapping(unit, workspace, state));

    private static ImportReconciliation ApplyMapping(string unit, EngagementWorkspace workspace, EnterpriseState state)
    {
        var preview = Map(state);
        if (preview.Rows.Length == 0) return new(0, 0, 0, 0, [], false);
        var csv = "engagement,source,owner,due,legacyStatus,openTasks\n" + string.Join('\n', preview.Rows.Select(row =>
            $"{row.Id},{row.Source},{CsvField(row.Owner)},{row.Due:yyyy-MM-ddTHH:mm:ss'Z'},{row.Status},cash|reconciliation|fees"));
        var before = workspace.Cases.Count;
        var result = EngagementImport.Apply(workspace, new(csv, false));
        foreach (var row in workspace.Cases.Skip(before))
            ApplyCashPolicy(unit, EngagementStore.Task(row, "cash"), state.Policy);
        return result;
    }

    private static string CsvField(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    internal static MappingPreview Map(EnterpriseState state)
    {
        var mapping = state.Mapping;
        var owners = mapping.Owners.ToDictionary(code => code.Code, code => code.Value, StringComparer.Ordinal);
        var statuses = mapping.Statuses.ToDictionary(code => code.Code, code => code.Value, StringComparer.Ordinal);
        var rows = new List<MappedSource>();
        var holds = new List<MappingHold>();
        var repeated = 0;
        foreach (var sameSource in state.Source.GroupBy(row => row.Source))
        {
            var row = sameSource.First();
            if (sameSource.Any(other => other != row))
            {
                holds.Add(new(row.Source, "source_conflict", "Source identity repeats with different values."));
                continue;
            }
            repeated += sameSource.Count() - 1;
            if (!owners.TryGetValue(row.OwnerCode, out var owner))
            {
                holds.Add(new(row.Source, "owner", "Resolve the owner code in the mapping."));
                continue;
            }
            var id = mapping.IdColumn == "reference" ? row.Reference : row.Alternate;
            var amount = mapping.AmountColumn == "gross" ? row.Gross : row.Forecast;
            if (!statuses.TryGetValue(row.Status, out var status) ||
                !DateOnly.TryParseExact(row.Date, mapping.DatePattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                !decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var dollars) ||
                dollars < 0 || dollars > 10_000_000 || decimal.Truncate(dollars * 100) != dollars * 100)
            {
                holds.Add(new(row.Source, "row_value", "Correct the date, amount or status mapping."));
                continue;
            }
            var due = new DateTimeOffset(date.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero).AddMinutes(state.Policy.DeadlineMinutes);
            rows.Add(new(id, row.Source, owner, due, (long)(dollars * 100), status, row.FeePresent));
        }
        var conflicts = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).SelectMany(group => group).ToArray();
        foreach (var row in conflicts)
            holds.Add(new(row.Source, "case_conflict", "Two source rows map to the same engagement."));
        rows.RemoveAll(row => conflicts.Contains(row));
        return new(state.Source.Count, rows.Count, repeated, rows.ToArray(), holds.ToArray());
    }
}

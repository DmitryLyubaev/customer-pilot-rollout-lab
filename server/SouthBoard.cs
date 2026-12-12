internal sealed partial class FieldVisit
{
    public required FieldEvent Current { get; set; }
    public long JobId => Current.JobId;
    public string Reference => Current.Reference;
    public string Status { get; set; } = "Assigned";
    public long VerifiedAt { get; set; }
    public string Source { get; set; } = "Partner history";
    public string? Issue { get; set; }
}

internal sealed partial class SouthState
{
    public List<FieldVisit> Jobs { get; set; } = [];
    public long Seconds { get; set; }
    internal FieldVisit Visit(string reference) =>
        Jobs.SingleOrDefault(j => j.Reference == reference) ?? throw new RolloutConflict("Choose an eligible South visit.");
}

internal sealed partial class SouthService
{
    internal static readonly string[] Cohort = ["RG-S-202","RG-S-203","RG-S-204"];

    private async Task<long> Now()
    {
        await using var command = source.CreateCommand("SELECT seconds FROM dispatch_clock");
        return (long)(await command.ExecuteScalarAsync())!;
    }

    internal Task<bool> Launch() => Change(async s =>
    {
        if (s.Active == null || !(await dispatch.Pilot()).Active.Contains("South"))
            throw new RolloutConflict("Activate the reviewed field mapping first.");
        foreach (var reference in Cohort)
        {
            if (s.Jobs.Any(j => j.Reference == reference)) continue;
            // Only create appointments. Confirmation and dispatch go through the original workers.
            await using var command = source.CreateCommand("""
                WITH appointment AS (
                    INSERT INTO dispatch_visit VALUES ($1,'South','2026-12-08 06:00Z') ON CONFLICT DO NOTHING
                )
                INSERT INTO booking(account_id,reference,status) VALUES ('rivergum',$1,'Pending') ON CONFLICT DO NOTHING
                """);
            command.Parameters.AddWithValue(reference);
            await command.ExecuteNonQueryAsync();
            var visit = await Confirm(reference,"Linked");
            var history = await partner.Field<FieldEvent[]>($"field/{visit.JobId}/history");
            var first = history.FirstOrDefault();
            if (first == null || first.JobId != visit.JobId || first.Reference != reference || first.Depot != "South" ||
                first.Revision != 1 || s.Active.Translate(first.Code) != "Assigned")
                throw new RolloutConflict("The partner assignment needs review.");
            s.Jobs.Add(new FieldVisit { Current = first, Inbox = [first], VerifiedAt = s.Seconds });
        }
        return true;
    });
}

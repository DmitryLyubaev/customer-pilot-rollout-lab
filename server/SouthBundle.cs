using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal sealed record CaseBundle(Dictionary<string,string> Files, Dictionary<string,string> Sha256);

internal sealed partial class SouthService
{
    internal async Task<CaseBundle> Bundle(string reference, Guid id)
    {
        var state = await Read();
        var job = state.Visit(reference);
        var incident = job.Cases.SingleOrDefault(c => c.Id == id)
            ?? throw new RolloutConflict("Select this job's case.");
        var expected = job.Change?.Receipt?.Evidence ?? job.Observed;
        var map = state.Active!;
        // Only server-generated facts. Omit free text, headers, payloads and operator notes.
        var facts = new
        {
            reference, job.JobId, caseId = id, incident.Opened, incident.Closed, incident.Owner,
            mapping = new { map.Name, map.Id, map.Contract },
            portal = new { job.Status, job.Current.Revision, job.Current.Technician },
            partner = expected == null ? null : new { status = map.Translate(expected.Code),expected.Revision,expected.Technician },
            operation = job.Change?.Order.Id, outcome = job.Change?.Outcome
        };
        var lines = job.Timeline.Where(line => line.At >= incident.Opened && line.At <= (incident.Closed ?? long.MaxValue))
            .Select(line => line.Summary.StartsWith("Unmapped") ? line with { Summary = "Unmapped notification" } : line);
        var files = new Dictionary<string,string>
        {
            ["case.json"] = JsonSerializer.Serialize(facts,Json),
            ["timeline.json"] = JsonSerializer.Serialize(lines,Json),
            ["questions.txt"] = incident.Closed != null ? "Resolved. Verify the original technician record with the supervisor."
                : "Which technician is travelling? Compare the latest partner revision and verify any pending receipt before changing staff."
        };
        return new(files,files.ToDictionary(pair => pair.Key, pair =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(pair.Value)))));
    }
}

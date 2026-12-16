using System.Security.Cryptography;
using System.Text.Json;

internal sealed record ScheduleLine(string Id, int Cents);
internal sealed record UploadSchedule(string Schedule, ScheduleLine[] Lines, string Reason);
internal sealed record ScheduleRevision(string Schedule, int Number, string Digest, string Uploader,
    string Reason, DateTimeOffset At, ScheduleLine[] Lines)
{
    public string Revision => Schedule + Number;
}
internal sealed record EvidenceRef(string Schedule, string Revision, string Digest);

internal sealed partial class EngagementStore
{
    internal Task<ScheduleRevision> Evidence(string team,string id,UploadSchedule input,string actor)
    {
        EngagementActor.InTeam(team,actor,"preparer");
        Reason(input.Reason);
        if (input.Schedule is not ("B" or "F") || input.Lines is not { Length: >0 and <=100 } ||
            input.Lines.Any(l=>l==null || !EngagementImport.StableId(l.Id) || l.Cents<0) ||
            input.Lines.Select(l=>l.Id).Distinct(StringComparer.Ordinal).Count()!=input.Lines.Length)
            throw new EngagementError("invalid_schedule","Use unique stable line IDs and nonnegative integer cents.",400);

        var lines = input.Lines.OrderBy(l=>l.Id,StringComparer.Ordinal).ToArray();
        var digest = Digest(lines);
        return Change(team,state =>
        {
            var engagement = Case(state,id);
            var current = Latest(engagement,input.Schedule);
            if (current?.Digest == digest) return current;
            var revision = new ScheduleRevision(input.Schedule,(current?.Number ?? 0)+1,digest,actor,input.Reason.Trim(),state.Now,lines);
            engagement.Documents.Add(revision);
            if (current != null || engagement.SignOffs.Count > 0)
            {
                engagement.Revision++;
                Record(state,engagement,"Replace evidence",null,actor,input.Reason,
                    [new(revision.Schedule,revision.Revision,revision.Digest)]);
                foreach (var task in engagement.Tasks)
                {
                    var evidence = References(engagement,task);
                    if (evidence != null && !task.Dependencies.Contains(input.Schedule,StringComparer.Ordinal)) continue;
                    task.Version++;
                    task.State = evidence == null ? "Manual review" : "Reopened";
                    task.Approval = null;
                    task.SubmittedEvidence = [];
                    Record(state,engagement,task.State,task.Id,actor,
                        evidence == null ? "Evidence dependencies are incomplete" : "A reviewed source changed",evidence);
                }
            }
            else
            {
                foreach (var task in engagement.Tasks.Where(t=>t.State=="Manual review" && References(engagement,t)!=null))
                {
                    task.State="Reopened";
                    task.Version++;
                }
            }
            return revision;
        });
    }

    internal static EngagementCase Case(EngagementWorkspace state,string id) =>
        state.Cases.SingleOrDefault(c=>c.Id==id) ?? throw new EngagementError("engagement_missing","Engagement unavailable in this team.",404);

    private static string Digest<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value,Json)));

    internal static ScheduleRevision? Latest(EngagementCase engagement,string name) =>
        engagement.Documents.LastOrDefault(d=>d.Schedule==name);

    internal static EvidenceRef[]? References(EngagementCase row,EngagementTask task)
    {
        if (task.Dependencies.Length == 0) return null;
        var current = task.Dependencies.Order(StringComparer.Ordinal).Select(d=>Latest(row,d)).ToArray();
        return current.Any(d=>d==null) ? null : current.Select(d=>new EvidenceRef(d!.Schedule,d.Revision,d.Digest)).ToArray();
    }

    private static void Reason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 160)
            throw new EngagementError("reason_required","Record a short reason.",400);
    }
}

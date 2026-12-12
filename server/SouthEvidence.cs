internal sealed record SupportFacts(string Reference, long JobId, string Depot, string Technician, string Status,
    int Revision, long AgeSeconds, string Decision, string? Uncertainty, Guid EventId, Guid? CaseId,
    List<EvidenceLine> Timeline);

internal sealed partial class SouthService
{
    internal async Task<SupportFacts> Evidence(string reference)
    {
        var state = await Read();
        var job = state.Visit(reference);
        return new(reference, job.JobId,"South",job.Current.Technician,job.Status,job.Current.Revision,
            state.Seconds-job.VerifiedAt, Explain(state,job),job.Issue,job.Current.Id,job.OpenCase?.Id,job.Timeline);
    }

    private static string Explain(SouthState s, FieldVisit job)
    {
        if (job.Issue != null) return "Keep the assignment. " + job.Issue;
        if (job.Change != null) return $"{job.Change.Outcome} · {job.Current.Technician} · {job.Status}. Check operation {job.Change.Order.Id} before another change.";
        if (job.Status != "Assigned") return $"Keep {job.Current.Technician}. Visit is {job.Status}.";
        if (s.Mode != "Pilot") return "Changes are on hold. Keep the current technician.";
        if (s.Seconds-job.VerifiedAt >= 600) return "Evidence expired. Check the partner.";
        return "Assigned. Obtain a fresh review before changing technician.";
    }
}

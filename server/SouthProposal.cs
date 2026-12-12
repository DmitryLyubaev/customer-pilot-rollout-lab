internal sealed record ChangeRequest(string Reference, string Proposed, string Reason);
internal sealed record Proposal(Guid Id, string Reference, long JobId, string Depot, int Revision, string Original,
    string Proposed, string Reason, long Expires, Guid Mapping, Guid EventId);

internal sealed partial class FieldVisit
{
    public Proposal? Review { get; set; }
    public Guid? Approval { get; set; }
}

internal sealed partial class SouthService
{
    private async Task Eligible(SouthState s, FieldVisit job, bool verify)
    {
        if (s.Mode != "Pilot" || s.Active == null || !job.CanReview || s.Seconds - job.VerifiedAt >= 600 ||
            !(await dispatch.Pilot()).Active.Contains("South"))
            throw new RolloutConflict("Only a current Assigned South visit can change. Check the partner.");
        if (verify && (await Snapshot(job.JobId)).Event != job.Current)
            throw new RolloutConflict("Partner evidence changed or is unavailable. Check before assigning.");
    }

    internal Task<Proposal> Propose(ChangeRequest input) => Change(async s =>
    {
        var job = s.Visit(input.Reference);
        await Eligible(s,job,true);
        if (input.Proposed is not ("Ari" or "Bea" or "Cam" or "Dee") || job.Current.Technician == input.Proposed ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 160)
            throw new RolloutConflict("Choose a different technician and give a short reason.");
        job.Approval = null;
        job.Review = new(Guid.NewGuid(),job.Reference,job.JobId,"South",job.Current.Revision,job.Current.Technician,
            input.Proposed,input.Reason.Trim(),s.Seconds+600,s.Active!.Id,job.Current.Id);
        job.Log(s.Seconds,"Reviewed assignment for " + input.Proposed);
        return job.Review;
    });

    private static void CurrentReview(SouthState s, FieldVisit job, Proposal proposal)
    {
        if (job.Review != proposal || s.Seconds >= proposal.Expires || job.Current.Id != proposal.EventId ||
            s.Active!.Id != proposal.Mapping)
            throw new RolloutConflict("This review has expired or changed. Start a fresh review.");
    }

    internal Task<bool> Approve(Proposal proposal) => Change(async s =>
    {
        var job = s.Visit(proposal.Reference);
        await Eligible(s,job,true);
        CurrentReview(s,job,proposal);
        using var approval = BookingTelemetry.Source.StartActivity("south.assignment.approve");
        approval?.SetTag("south.visit",proposal.Reference);
        approval?.SetTag("south.review",proposal.Id.ToString());
        job.Approval = proposal.Id;
        job.Log(s.Seconds,"Supervisor approved " + proposal.Proposed);
        return true;
    });
}

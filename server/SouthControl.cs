internal sealed record SupervisorReason(string Reason);
internal sealed record ControlDecision(string Mode, string Actor, long Seconds, string Reason, string? Evidence);

internal sealed partial class SouthState
{
    public string Mode { get; set; } = "Pilot";
    public int Failures { get; set; }
    public bool ProbePassed { get; set; }
    public List<ControlDecision> Decisions { get; set; } = [];

    internal void Control(string mode, string reason, string actor = "Supervisor", string? evidence = null)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 180) throw new RolloutConflict("Record a short decision reason.");
        Mode = mode;
        Decisions.Add(new(mode,actor,Seconds,reason.Trim(),evidence));
        ProbePassed = false;
        foreach (var job in Jobs)
        {
            if (job.Change == null) { job.Review = null; job.Approval = null; }
            job.Log(Seconds,"South control · " + mode);
        }
    }
}

internal sealed partial class SouthService
{
    internal Task<bool> Resume(SupervisorReason input) => Change(async s =>
    {
        if (s.Mode != "Suspended" || !s.ProbePassed)
            throw new RolloutConflict("Run a healthy South probe before resuming.");
        foreach (var job in s.Jobs)
            if ((await Snapshot(job.JobId)).Event != job.Current)
                throw new RolloutConflict("Recheck outstanding South visits.");
        s.Control("Pilot",input.Reason);
        return true;
    });
}

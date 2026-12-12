internal sealed record ShiftDecision(string Action, string Reason, string? Evidence);

internal sealed partial class SouthService
{
    private readonly SemaphoreSlim shortcut = new(1);

    // A disposable, scripted supervisor rehearsal. Run the same operations as the long path.
    internal async Task<bool> Quick()
    {
        await shortcut.WaitAsync();
        try
        {
            if ((await Read()).Ready) throw new RolloutConflict("Refresh the current rehearsal.");
            await Prepare();
            await PreviewMap("Swapped");
            var verified = await PreviewMap("Standard");
            await Accept(new(verified.Id,"South","Simulated supervisor checked all four shadow examples"));
            await Enable(verified.Id);
            await Launch();
            await Move(new("RG-S-202","GO",false));
            return true;
        }
        finally { shortcut.Release(); }
    }

    internal Task<bool> DecideShift(ShiftDecision input) => Change(async s =>
    {
        if (s.Jobs.Count == 0 || s.Mode == "Supervised")
            throw new RolloutConflict("Supervised handling requires a fresh rehearsal to reactivate.");
        switch (input.Action)
        {
            case "Continue":
                var report = await CompareShift(s,"Healthy");
                if (s.Mode == "Suspended" || !report.Clear || input.Evidence != report.Id ||
                    !(await dispatch.Pilot()).Active.Contains("South"))
                    throw new RolloutConflict("Compare again. Only complete, current South evidence can continue.");
                s.Control("Pilot",input.Reason,evidence:report.Id);
                break;
            case "Hold":
                // A manual hold cannot bypass the separate healthy-probe requirement.
                s.Control(s.Mode == "Suspended" ? "Suspended" : "Hold",input.Reason);
                break;
            case "Rollback":
                s.Control("Supervised",input.Reason);
                break;
            default: throw new RolloutConflict("Choose continue, hold or rollback.");
        }
        return true;
    });
}

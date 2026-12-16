internal sealed record ExerciseSetting(string Mode = "off", bool Paused = false);
internal sealed record ExerciseClock(int Minutes);
internal sealed record UnsentRelease(Guid Operation, int Revision, Guid SignOff, int Attempts);
internal sealed record ExerciseAttempt(Guid Operation, string Reference, int Revision, Guid SignOff,
    string Outcome, DateTimeOffset At, string Actor);
internal sealed record ExerciseView(ExerciseSetting Setting, ExerciseAttempt[] Attempts, int OutageLimit, int SlowMilliseconds);

internal sealed partial class EnterpriseState
{
    public ExerciseSetting Exercise { get; set; } = new();
    public List<ExerciseAttempt> ExerciseAttempts { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    internal const int OutageLimit = 2;
    internal const int SlowMilliseconds = 350;

    internal Task<ExerciseSetting> SetExercise(string unit, string actor, ExerciseSetting input) => Change(unit, (workspace, state) =>
    {
        if (input.Mode is not ("off" or "unavailable" or "slow" or "lost"))
            throw new EngagementError("invalid_exercise", "Choose off, unavailable, slow or lost reply.", 400);
        if (state.Exercise != input && state.Incidents.LastOrDefault() is { Status: not "Resolved" } incident)
            incident.Timeline.Add(new(workspace.Now, actor, "Exercise changed", input.Paused ? "Paused" : input.Mode));
        return state.Exercise = input;
    });

    internal Task<DateTimeOffset> AdvanceOperations(string unit, string actor, ExerciseClock input) =>
        engagements.Advance(unit, input.Minutes, actor);

    internal static string? HoldExercise(EngagementWorkspace workspace, EnterpriseState state, EngagementCase row,
        ReleaseEngagement request, string actor)
    {
        if (state.Exercise.Paused) return "exercise_paused";
        var prior = row.UnsentRelease is { } saved && saved.Revision == request.Revision && saved.SignOff == request.SignOff
            ? saved : null;
        if (prior is not null && prior.Operation != request.Operation) return "retry_original";
        if (state.Exercise.Mode != "unavailable") return null;
        var attempts = prior?.Attempts ?? 0;
        if (attempts >= OutageLimit) return "retry_budget";
        row.UnsentRelease = new(request.Operation, request.Revision, request.SignOff, attempts + 1);
        RecordExercise(workspace, state, row.Id, request, actor, "Unavailable before send");
        return "partner_unavailable";
    }

    internal static void RecordExercise(EngagementWorkspace workspace, EnterpriseState state, string reference,
        ReleaseEngagement request, string actor, string outcome)
    {
        state.ExerciseAttempts.Add(new(request.Operation, reference, request.Revision, request.SignOff, outcome, workspace.Now, actor));
        if (outcome == "Committed with lost reply" && state.Incidents.All(item => item.Status == "Resolved"))
        {
            var alert = new SignalAlert(Guid.NewGuid(), "Response loss", workspace.Now);
            state.SignalHistory.Add(alert);
            GroupAlert(actor[..actor.LastIndexOf('-')], state, alert, actor);
        }
        IncidentRecovery(state, workspace.Now, actor, reference, request.Operation, outcome);
    }

    internal static void IncidentRecovery(EnterpriseState state, DateTimeOffset at, string actor, string reference,
        Guid operation, string outcome)
    {
        var incident = state.Incidents.LastOrDefault(item => item.Status != "Resolved");
        incident?.Timeline.Add(new(at, actor, outcome, reference, "operation/" + operation));
    }
}

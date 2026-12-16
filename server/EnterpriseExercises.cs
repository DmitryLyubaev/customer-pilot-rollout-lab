internal sealed record ExerciseSetting(string Mode = "off", bool Paused = false);
internal sealed record ExerciseClock(int Minutes);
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

    internal Task<ExerciseSetting> SetExercise(string unit, ExerciseSetting input) => Change(unit, (_, state) =>
    {
        if (input.Mode is not ("off" or "unavailable" or "slow" or "lost"))
            throw new EngagementError("invalid_exercise", "Choose off, unavailable, slow or lost reply.", 400);
        return state.Exercise = input;
    });

    internal Task<DateTimeOffset> AdvanceOperations(string unit, string actor, ExerciseClock input) =>
        engagements.Advance(unit, input.Minutes, actor);

    internal static string? HoldExercise(EngagementWorkspace workspace, EnterpriseState state, EngagementCase row,
        ReleaseEngagement request, string actor)
    {
        if (state.Exercise.Paused) return "exercise_paused";
        var attempts = state.ExerciseAttempts.Where(item => item.Operation == request.Operation).ToArray();
        if (attempts.Any(item => item.Reference != row.Id || item.Revision != request.Revision || item.SignOff != request.SignOff))
            return "stale_operation";
        if (state.Exercise.Mode != "unavailable") return null;
        if (attempts.Length >= OutageLimit) return "retry_budget";
        RecordExercise(workspace, state, row.Id, request, actor, "Unavailable before send");
        return "partner_unavailable";
    }

    internal static void RecordExercise(EngagementWorkspace workspace, EnterpriseState state, string reference,
        ReleaseEngagement request, string actor, string outcome)
    {
        state.ExerciseAttempts.Add(new(request.Operation, reference, request.Revision, request.SignOff, outcome, workspace.Now, actor));
        IncidentRecovery(state, workspace.Now, actor, reference, request.Operation, outcome);
    }

    internal static void IncidentRecovery(EnterpriseState state, DateTimeOffset at, string actor, string reference,
        Guid operation, string outcome)
    {
        var incident = state.Incidents.LastOrDefault(item => item.Status != "Resolved");
        incident?.Timeline.Add(new(at, actor, outcome, reference, "operation/" + operation));
    }
}

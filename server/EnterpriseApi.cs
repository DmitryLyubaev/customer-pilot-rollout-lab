internal static partial class EnterpriseApi
{
    internal static void MapEnterprise(this WebApplication app)
    {
        var api = app.MapGroup("/api/enterprise");
        api.MapGet("/{unit}", async (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context);
            var (state, expansion) = await store.ReadOnboarding(unit);
            return new { unit, state.Mode, state.Discovery, state.Policy, state.Mapping, state.SourceRevision, state.Readiness, state.ReadinessCurrent, state.Comparison, state.ComparisonCurrent,
                state.Checkpoint, state.PendingReconciliation, state.Acceptance, Decision = EnterpriseStore.Decision(unit, state, expansion),
                state.RemediationHistory };
        });
        api.MapPost("/{unit}/discovery", (string unit, DiscoveryResolution input, EnterpriseStore store, HttpContext context) =>
            store.Resolve(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/policy", (string unit, PolicyEdit input, EnterpriseStore store, HttpContext context) =>
            store.Policy(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/mapping", (string unit, EnterpriseMapping input, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.SaveMapping(unit, input);
        });
        api.MapPost("/{unit}/map-preview", (string unit, System.Text.Json.JsonElement input, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context);
            try
            {
                var draft = input.ValueKind == System.Text.Json.JsonValueKind.Object && input.TryGetProperty("revision", out _)
                    ? System.Text.Json.JsonSerializer.Deserialize<EnterpriseMapping>(input,
                        new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))
                    : null;
                return store.PreviewMapping(unit, draft);
            }
            catch (System.Text.Json.JsonException)
            {
                throw new EngagementError("invalid_mapping", "Enter a valid mapping object.", 400);
            }
        });
        api.MapPost("/{unit}/import", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            return store.ImportMapped(unit, Actor(unit, context, "preparer").Id);
        });
        api.MapPost("/{unit}/readiness", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.Assess(unit);
        });
        api.MapPost("/{unit}/source", (string unit, SourceCorrection input, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "preparer");
            return store.CorrectSource(unit, input);
        });
        api.MapPost("/{unit}/parallel", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.Compare(unit);
        });
        api.MapPost("/{unit}/cutover", (string unit, CutoverRequest input, EnterpriseStore store, HttpContext context) =>
            store.Cutover(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/acceptance", (string unit, EnterpriseStore store, HttpContext context) =>
            store.Accept(unit, Actor(unit, context, "partner").Id));
        api.MapPost("/{unit}/supervise", (string unit, SupervisorApproval input, EnterpriseStore store, HttpContext context) =>
            store.Supervise(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/intake", (string unit, SupportReport input, HttpContext context) =>
            AskSupport(unit, context, "intake", input));
        api.MapPost("/{unit}/investigate", (string unit, SupportReport input, HttpContext context) =>
            AskSupport(unit, context, "investigate", input));
        api.MapGet("/{unit}/evidence/{reference}", (string unit, string reference, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context);
            return store.Evidence(unit, reference);
        });
        api.MapPost("/{unit}/remediation", (string unit, RemediationInput input, EnterpriseStore store, HttpContext context) =>
            store.RecordRemediation(unit, Actor(unit, context, "partner").Id, input));
        api.MapGet("/{unit}/adoption", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            return store.Adoption(unit, Actor(unit, context, "partner").Id);
        });
        api.MapPost("/{unit}/expansion-uat", (string unit, EnterpriseStore store, HttpContext context) =>
            store.TrialExpansion(unit, Actor(unit, context, "partner").Id));
        api.MapPost("/{unit}/expansion-approve", (string unit, ExpansionApprovalRequest input, EnterpriseStore store, HttpContext context) =>
            store.ApproveExpansion(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/dismiss-guidance", (string unit, DismissGuide input, EnterpriseStore store, HttpContext context) =>
            store.Dismiss(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/usage-action", (string unit, UsageAction input, EnterpriseStore store, HttpContext context) =>
            store.RecordUsage(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/baseline", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.FreezeBaseline(unit);
        });
        api.MapGet("/{unit}/operations", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.Operations(unit);
        });
        api.MapPost("/{unit}/objectives", (string unit, ObjectiveConfig input, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.SetObjectives(unit, input);
        });
        api.MapPost("/{unit}/observe", (string unit, SignalRequest input, EnterpriseStore store, HttpContext context) =>
        {
            return store.Observe(unit, Actor(unit, context, "partner").Id, input);
        });
        api.MapPost("/{unit}/exercise", (string unit, ExerciseSetting input, EnterpriseStore store, HttpContext context) =>
        {
            return store.SetExercise(unit, Actor(unit, context, "partner").Id, input);
        });
        api.MapPost("/{unit}/ops-clock", (string unit, ExerciseClock input, EnterpriseStore store, HttpContext context) =>
            store.AdvanceOperations(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/incident", (string unit, IncidentCommand input, EnterpriseStore store, HttpContext context) =>
            store.UpdateIncident(unit, Actor(unit, context, "partner").Id, input));
        api.MapPost("/{unit}/objective-check", (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context, "partner");
            return store.CheckObjectives(unit);
        });
        api.MapGet("/{unit}/decision", async (string unit, EnterpriseStore store, HttpContext context) =>
        {
            Actor(unit, context);
            var (state, expansion) = await store.ReadOnboarding(unit);
            return EnterpriseStore.Decision(unit, state, expansion);
        });
    }

    private static EngagementActor Actor(string unit, HttpContext context, string? role = null)
    {
        EnterpriseStore.RequireUnit(unit);
        return EngagementActor.InTeam(unit, context.Request.Headers["X-Review-Actor"].ToString(), role);
    }
}

using System.Security.Cryptography;
using System.Text.Json;

internal sealed record ExpansionCheck(string Id, string Expected, bool Passed);
internal sealed record ExpansionMetric(string Id, string Label, int? Baseline, string Target, int? Observed);
internal sealed record ExpansionAcceptance(Guid Id, string Stamp, string Actor, DateTimeOffset At, ExpansionCheck[] Checks)
{
    public bool Passed => Checks.All(check => check.Passed);
}
internal sealed record ExpansionApprovalRequest(string Stamp, Guid Acceptance, string Reason);
internal sealed record ExpansionApproval(Guid Id, Guid Acceptance, string Candidate, string Stamp, string Actor, string Reason, DateTimeOffset At);
internal sealed record ExpansionReport(string Unit, string Mode, string Recommendation, bool Eligible, string Stamp, string Candidate,
    DateTimeOffset? Start, DateTimeOffset? End, Guid? LegacyEvidence, ExpansionMetric[] Metrics, string[] Blockers, string Owner,
    string NextStep, string Fallback, ExpansionCheck[] Checks, ExpansionAcceptance? Acceptance, ExpansionApproval? Approval,
    AdoptionEvent[] Evidence, LegacyBaseline? Legacy, CaseFriction[] Friction, UsageObservation[] Usage);

internal sealed partial class EnterpriseState
{
    public ExpansionAcceptance? ExpansionAcceptance { get; set; }
    public List<ExpansionApproval> ExpansionApprovals { get; init; } = [];
}

internal sealed partial class EnterpriseStore
{
    internal Task<ExpansionAcceptance> TrialExpansion(string unit, string actor) => Change(unit, (workspace, state) =>
    {
        var current = Expansion(unit, workspace, state, MeasureAdoption(unit, workspace, state));
        return state.ExpansionAcceptance = new(Guid.NewGuid(), current.Stamp, actor, workspace.Now, current.Checks);
    });

    internal Task<ExpansionApproval> ApproveExpansion(string unit, string actor, ExpansionApprovalRequest input) =>
        Change(unit, (workspace, state) =>
        {
            var current = Expansion(unit, workspace, state, MeasureAdoption(unit, workspace, state));
            if (!current.Eligible || input.Stamp != current.Stamp || current.Acceptance is not { } accepted || accepted.Id != input.Acceptance)
                throw new EngagementError("expansion_hold", "Review and accept the current scoped evidence before approving expansion.");
            var reason = RequiredText(input.Reason);
            if (current.Approval is { } prior)
                return prior.Reason == reason && prior.Actor == actor ? prior :
                    throw new EngagementError("expansion_already_decided", "This acceptance already has a decision. Run a fresh trial to change it.");
            var approval = new ExpansionApproval(Guid.NewGuid(), accepted.Id, current.Candidate, current.Stamp, actor, reason, workspace.Now);
            state.ExpansionApprovals.Add(approval);
            return approval;
        });

    private static Guid? ExpansionAuthority(string unit, EngagementWorkspace workspace, EnterpriseState state) =>
        unit == "ridge" ? Expansion(unit, workspace, state, MeasureAdoption(unit, workspace, state)).Approval?.Id : null;

    private static Guid? RequireExpansion(string unit, EngagementWorkspace workspace, EnterpriseState state)
    {
        var approval = ExpansionAuthority(unit,workspace,state);
        if (unit == "ridge" && approval is null)
            throw new EngagementError("expansion_hold", "Record a fresh Ridge expansion approval against the current evidence.");
        return approval;
    }

    internal async Task<(EnterpriseState State, Guid? Expansion)> ReadOnboarding(string unit)
    {
        var workspace = await engagements.Read(unit);
        var state = Scope(unit, workspace.Enterprise);
        return (state, ExpansionAuthority(unit,workspace,state));
    }

    private static ExpansionReport Expansion(string unit, EngagementWorkspace workspace, EnterpriseState state, AdoptionEvidence observed)
    {
        var baseline = state.Baseline;
        var health = DescribeHealth(unit,workspace,state);
        var candidate = Candidate(state);
        var control = unit == "plains";
        var coverage = baseline is null ? (int?)null :
            observed.Workflows.First(item => item.Workflow == "Import").Completed * 100 / baseline.Cohort.Length;
        var incident = state.Incidents.LastOrDefault();
        var activeIncident = incident is { Status: not "Resolved" };
        var mapped = Map(state).Rows;
        var materialized = mapped.Length > 0 && mapped.All(row => state.MaterializedSources.GetValueOrDefault(row.Source) == row);
        var window = baseline is not null && workspace.Now >= baseline.Start && workspace.Now < baseline.End;
        ExpansionCheck[] checks =
        [
            new("scope", "Keep the Plains control on its existing workflow", !control),
            new("baseline", "Freeze the legacy cohort and measure inside its reporting window", window),
            new("readiness", "Resolve every blocker against current source, mapping and policy", state.ReadinessCurrent && state.Readiness?.Ready == true),
            new("parallel", "Reconcile the current parallel comparison by source row", state.ComparisonCurrent && state.Comparison?.Reconciled == true),
            new("coverage", "Import every frozen cohort source", coverage == 100),
            new("materialized", "Refresh imported cases to the current mapped source revision", materialized),
            new("recovery", "Verify outstanding receipts and close any open incident before expansion",
                health.Unresolved == 0 && !activeIncident && !state.PendingReconciliation)
        ];
        var stamp = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            unit, candidate, Readiness = state.Readiness?.Id, Comparison = state.Comparison?.Id,
            Baseline = baseline?.LegacyEvidence, window, health.Unresolved, state.PendingReconciliation,
            Incident = incident is null ? null : new { incident.Id, incident.Status, incident.ClosedAt, Entries = incident.Timeline.Count },
            state.MaterializedSources,
            Events = observed.Events.Select(item => item.Id), Usage = state.UsageObservations.Select(item => item.Id),
            Cases = workspace.Cases.Select(row => new
            {
                row.Id, row.Revision, row.PendingReceiptOperation,
                Documents = row.Documents.Select(doc => new { doc.Schedule, doc.Revision, doc.Digest }),
                Tasks = row.Tasks.Select(task => new { task.Id, task.Version, task.State, task.Dependencies }),
                Signoffs = row.SignOffs.Select(signoff => signoff.Id),
                Receipts = row.Receipts.Select(receipt => new { receipt.Operation, Pending = state.ReceiptPending(receipt.Operation) }),
            }),
        })));
        var acceptance = state.ExpansionAcceptance is { } last && last.Stamp == stamp ? last : null;
        var eligible = !control && checks.All(check => check.Passed) && acceptance?.Passed == true;
        var approval = eligible && state.ExpansionApprovals.LastOrDefault() is { } recorded &&
            recorded.Stamp == stamp && recorded.Acceptance == acceptance!.Id ? recorded : null;
        var blockers = checks.Where(check => !check.Passed).Select(check => check.Expected).ToList();
        if (!control && state.ReadinessCurrent && state.Readiness is { } readiness)
            blockers.AddRange(readiness.Issues.Where(issue => issue.Blocking).Select(issue =>
                (issue.Source is { } source ? source + " · " : "") + issue.Correction));
        if (!control && blockers.Count == 0 && acceptance?.Passed != true)
            blockers.Add("Record a current expansion UAT pass.");
        var friction = Friction(workspace, state, observed.Events, includePause: false);
        UsageObservation[] usage = baseline is null ? [] : state.UsageObservations.Where(item => item.At >= baseline.Start && item.At < baseline.End).ToArray();
        ExpansionMetric[] metrics =
        [
            new("coverage", "Cohort import coverage (%)", baseline is null ? null : 100, "100%", coverage),
            new("touches", "Legacy touches and recorded candidate actions", baseline?.Counts.ManualTouches, "Reduce avoidable touches",
                baseline is null ? null : observed.Events.Length + friction.Sum(item => item.Manual)),
            new("rework", "Reopened reviews", baseline?.Counts.Rework, "Track against the frozen script",
                baseline is null ? null : observed.Events.Count(item => item.Kind is "Reopened" or "Policy reopening")),
            new("handoffs", "Legacy correct handoffs and candidate signed cases", baseline?.Counts.CorrectHandoffs, "All eligible handoffs correct",
                baseline is null ? null : observed.Events.Where(item => item.Kind == "Sign off").Select(item => item.Source).Distinct().Count()),
            new("blocked", "Currently held cases", baseline?.Counts.Blocked, "Document every hold",
                baseline is null ? null : friction.Count(item => item.State == "Intentional hold"))
        ];
        var next = control ? "Retain the Plains legacy control." : !eligible ? blockers.FirstOrDefault() ??
            "Recheck scoped evidence." : approval is null ? "Record a fresh explicit partner decision." :
            "Use the existing staged cutover controls when the operator schedules rollout.";
        return new(unit, state.Mode, control ? "LIMITED" : eligible ? "GO" : "HOLD", eligible, stamp, candidate,
            baseline?.Start, baseline?.End, baseline?.LegacyEvidence, metrics, blockers.ToArray(), state.Discovery.Owner, next,
            "Return the selected unit to legacy, retain committed receipts and reconcile the pending source delta.",
            checks, acceptance, approval, observed.Events, baseline, friction, usage);
    }
}

using System.Text.Json;
using Jarvis.Domain.Events;

namespace Jarvis.Domain.Automations;

/// <summary>
/// household-events 2.19–2.29: one flow, run on the server with the rights of <see cref="EffectiveUserId"/>. A household
/// flow whose actions go beyond its author waits for an admin (<see cref="ApprovalStatus.Pending"/>).
/// </summary>
public sealed class Automation
{
    public const int MaxNameLength = 100;
    public const int MaxErrorLength = 500;
    public const int MaxReasonLength = 300;
    public const int FailureLimit = 5;

    private Automation() { }

    public Guid Id { get; private set; }

    public EventScope Scope { get; private set; }

    public Guid? HouseholdId { get; private set; }

    public Guid AuthorUserId { get; private set; }

    public Guid EffectiveUserId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public bool Enabled { get; private set; }

    public ApprovalStatus ApprovalStatus { get; private set; }

    public string? ApprovalReason { get; private set; }

    public AutomationKind Kind { get; private set; }

    public int GraphVersion { get; private set; } = AutomationGraph.CurrentVersion;

    /// <summary>The flow as an <see cref="AutomationGraph"/>.</summary>
    public string GraphJson { get; private set; } = string.Empty;

    public bool AllowMembersToRun { get; private set; } = true;

    public bool AllowGuests { get; private set; }

    /// <summary>
    /// A household flow that only its author may run: one no admin has seen (a Member's, concerning only them) or one that
    /// acts on the author's own account.
    /// </summary>
    public bool AuthorOnlyRun { get; private set; }

    public DateTimeOffset? NextRunAt { get; private set; }

    /// <summary>The first version's flow, kept only for what was saved before graphs; read by the migration, never written.</summary>
    public string? TriggerJson { get; private set; }

    public string? ConditionJson { get; private set; }

    public string? ActionsJson { get; private set; }

    public string? LastTriggerStateJson { get; private set; }

    public string? ConfirmedActionsHash { get; private set; }

    public int ConsecutiveFailures { get; private set; }

    public bool DisabledByFailures { get; private set; }

    public DateTimeOffset? LastRunAt { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public AutomationGraph Graph => JsonSerializer.Deserialize<AutomationGraph>(GraphJson, FlowDefinition.Json)!;

    /// <summary>The event waited for; <c>null</c> for a manual or scheduled flow.</summary>
    public FlowTrigger? Trigger => Graph.Trigger;

    /// <summary>Every action of the flow; what a confirmation and an approval are about.</summary>
    public FlowActions Actions => Graph.Actions();

    public static Automation Create(EventScope scope, Guid? householdId, Guid authorUserId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Scope = scope,
        HouseholdId = scope == EventScope.Household ? householdId : null,
        AuthorUserId = authorUserId,
        EffectiveUserId = authorUserId,
        CreatedAt = now,
    };

    /// <summary>
    /// automations 2.35, 2.31: a throwaway copy for a dry run, which acts with the rights of whoever tries it. It keeps
    /// the id and author of the saved flow, so the log names it (marked as a trial) and "my account" stays its author's. Never stored.
    /// </summary>
    public static Automation Trial(
        Automation? saved, EventScope scope, Guid? householdId, Guid userId, AutomationGraph graph, DateTimeOffset now,
        AutomationKind kind = AutomationKind.Automation)
    {
        var trial = Create(scope, householdId, saved?.AuthorUserId ?? userId, now);
        trial.Id = saved?.Id ?? trial.Id;
        // The name is what tells a trial's calls apart in the action log.
        var name = saved is null ? "Próba" : $"Próba: {saved.Name}";
        trial.Name = name.Length > MaxNameLength ? name[..MaxNameLength] : name;
        trial.EffectiveUserId = userId;
        trial.Kind = kind;
        trial.GraphJson = JsonSerializer.Serialize(graph, FlowDefinition.Json);
        return trial;
    }

    /// <summary>Saves a flow of the first shape (<c>trigger → condition? → then / else</c>) as a graph.</summary>
    public void Define(
        string name, FlowTrigger trigger, FlowCondition? condition, FlowActions actions, Guid effectiveUserId, bool needsApproval,
        bool confirmed, DateTimeOffset now) =>
        DefineGraph(
            name, AutomationKind.Automation, AutomationGraph.FromFlow(trigger, condition, actions), true, false, effectiveUserId,
            needsApproval, confirmed, now);

    /// <summary>Saves the flow. One that needs an admin is switched off and waits; another runs at once.</summary>
    public void DefineGraph(
        string name, AutomationKind kind, AutomationGraph graph, bool allowMembersToRun, bool allowGuests, Guid effectiveUserId,
        bool needsApproval, bool confirmed, DateTimeOffset now, bool authorOnlyRun = false)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var graphJson = JsonSerializer.Serialize(graph, FlowDefinition.Json);
        if (GraphJson.Length == 0 || EventTriggersOf(Graph) != EventTriggersOf(graph))
        {
            LastTriggerStateJson = null;
        }

        Name = name.Trim();
        Kind = kind;
        GraphVersion = AutomationGraph.CurrentVersion;
        GraphJson = graphJson;
        AuthorOnlyRun = authorOnlyRun;
        AllowMembersToRun = !authorOnlyRun && allowMembersToRun;
        AllowGuests = !authorOnlyRun && allowGuests;
        // A confirmation covers the actions it was given for: other ones drop it (2.24). By hash, since the database
        // may give the stored JSON back in another shape.
        var hash = FlowDefinition.Hash(JsonSerializer.Serialize(graph.Actions(), FlowDefinition.Json));
        ConfirmedActionsHash = confirmed || ConfirmedActionsHash == hash ? hash : null;

        EffectiveUserId = effectiveUserId;
        ApprovalStatus = needsApproval ? ApprovalStatus.Pending : ApprovalStatus.Approved;
        ApprovalReason = null;
        Enabled = !needsApproval;
        ConsecutiveFailures = 0;
        DisabledByFailures = false;
        LastError = null;
        UpdatedAt = Stamp(now);
    }

    /// <summary>
    /// automations 2.10: sets <see cref="NextRunAt"/> to the first slot after <paramref name="now"/>, or clears it when
    /// there is nothing to wait for. Does not count as a change of the flow.
    /// </summary>
    public void Reschedule(TimeZoneInfo zone, DateTimeOffset now) =>
        NextRunAt = Enabled && ApprovalStatus == ApprovalStatus.Approved
            ? Graph.Schedules().Select(s => (DateTimeOffset?)s.Schedule.NextAfter(now, zone)).Min()
            : null;

    public bool IsConfirmed(FlowActions actions) =>
        ConfirmedActionsHash == FlowDefinition.Hash(JsonSerializer.Serialize(actions, FlowDefinition.Json));

    public FluentResults.Result SetEnabled(bool enabled, DateTimeOffset now)
    {
        if (enabled && ApprovalStatus != ApprovalStatus.Approved)
        {
            return FluentResults.Result.Fail(AutomationErrors.AwaitingApproval);
        }

        if (enabled && !Enabled)
        {
            ConsecutiveFailures = 0;
            DisabledByFailures = false;
            LastError = null;
            LastTriggerStateJson = null;
        }

        Enabled = enabled;
        NextRunAt = enabled ? NextRunAt : null;
        // While a request waits the time of the last save names what the admin sees: switching off keeps it.
        if (ApprovalStatus != ApprovalStatus.Pending)
        {
            UpdatedAt = now;
        }

        return FluentResults.Result.Ok();
    }

    /// <summary>
    /// Whether the flow was saved after <paramref name="seen"/>, so a decision made on what was shown then is not about
    /// this one. Compared in microseconds, which is what the database keeps.
    /// </summary>
    public bool ChangedSince(DateTimeOffset seen) => Stamp(seen) < Stamp(UpdatedAt);

    private static DateTimeOffset Stamp(DateTimeOffset at) => at.AddTicks(-(at.Ticks % TimeSpan.TicksPerMicrosecond));

    /// <summary>
    /// household-events 2.27: an admin's answer to a waiting request. Approved, it runs with that admin's rights; rejected,
    /// it stays off and tells its author why.
    /// </summary>
    public FluentResults.Result Decide(bool approve, Guid adminUserId, string? reason, DateTimeOffset now)
    {
        if (ApprovalStatus != ApprovalStatus.Pending)
        {
            return FluentResults.Result.Fail(AutomationErrors.NotPendingApproval);
        }

        var why = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        ApprovalStatus = approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        ApprovalReason = why is { Length: > MaxReasonLength } ? why[..MaxReasonLength] : why;
        Enabled = approve;
        if (approve)
        {
            EffectiveUserId = adminUserId;
            LastTriggerStateJson = null;
            ConsecutiveFailures = 0;
            DisabledByFailures = false;
            LastError = null;
        }

        UpdatedAt = now;
        return FluentResults.Result.Ok();
    }

    /// <summary>Something it needs is gone: it stops, and says why.</summary>
    public void Disable(string reason, DateTimeOffset now)
    {
        Enabled = false;
        NextRunAt = null;
        LastError = Cut(reason);
        UpdatedAt = now;
    }

    public void Observe(string? triggerState) => LastTriggerStateJson = triggerState;

    /// <summary>Keeps the outcome of a run; <c>true</c> when this failure switched the flow off (2.29).</summary>
    public bool Ran(AutomationRunStatus status, string? error, DateTimeOffset now, bool onlyDailyLimit = false)
    {
        LastRunAt = now;
        LastError = Cut(error);
        if (status == AutomationRunStatus.Succeeded)
        {
            ConsecutiveFailures = 0;
        }
        else if (status == AutomationRunStatus.Rejected)
        {
            Enabled = false;
            NextRunAt = null;
        }
        else if (!onlyDailyLimit && status is AutomationRunStatus.Failed or AutomationRunStatus.PartialFailure && ++ConsecutiveFailures >= FailureLimit)
        {
            Enabled = false;
            DisabledByFailures = true;
            NextRunAt = null;
            return true;
        }

        return false;
    }

    private static string EventTriggersOf(AutomationGraph graph) =>
        JsonSerializer.Serialize(graph.EventTriggers().Select(t => new { t.Node.Id, t.Trigger }), FlowDefinition.Json);

    private static string? Cut(string? text) => text is { Length: > MaxErrorLength } ? text[..MaxErrorLength] : text;
}

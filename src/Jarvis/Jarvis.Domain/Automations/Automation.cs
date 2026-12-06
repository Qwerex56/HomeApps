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

    public string TriggerJson { get; private set; } = string.Empty;

    public string? ConditionJson { get; private set; }

    public string ActionsJson { get; private set; } = string.Empty;

    public string? LastTriggerStateJson { get; private set; }

    public string? ConfirmedActionsHash { get; private set; }

    public int ConsecutiveFailures { get; private set; }

    public bool DisabledByFailures { get; private set; }

    public DateTimeOffset? LastRunAt { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public FlowTrigger Trigger => JsonSerializer.Deserialize<FlowTrigger>(TriggerJson, FlowDefinition.Json)!;

    public FlowCondition? Condition =>
        ConditionJson is null ? null : JsonSerializer.Deserialize<FlowCondition>(ConditionJson, FlowDefinition.Json);

    public FlowActions Actions => JsonSerializer.Deserialize<FlowActions>(ActionsJson, FlowDefinition.Json)!;

    public static Automation Create(EventScope scope, Guid? householdId, Guid authorUserId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Scope = scope,
        HouseholdId = scope == EventScope.Household ? householdId : null,
        AuthorUserId = authorUserId,
        EffectiveUserId = authorUserId,
        CreatedAt = now,
    };

    /// <summary>Saves the flow. One that needs an admin is switched off and waits; another runs at once.</summary>
    public void Define(
        string name, FlowTrigger trigger, FlowCondition? condition, FlowActions actions, Guid effectiveUserId, bool needsApproval,
        bool confirmed, DateTimeOffset now)
    {
        var triggerJson = JsonSerializer.Serialize(trigger, FlowDefinition.Json);
        if (triggerJson != TriggerJson)
        {
            LastTriggerStateJson = null;
        }

        Name = name.Trim();
        TriggerJson = triggerJson;
        ConditionJson = condition is null ? null : JsonSerializer.Serialize(condition, FlowDefinition.Json);
        ActionsJson = JsonSerializer.Serialize(actions, FlowDefinition.Json);
        // A confirmation covers the actions it was given for: other ones drop it (2.24). By hash, since the database
        // may give the stored JSON back in another shape.
        var hash = FlowDefinition.Hash(ActionsJson);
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
        LastError = Cut(reason);
        UpdatedAt = now;
    }

    public void Observe(string? triggerState) => LastTriggerStateJson = triggerState;

    /// <summary>Keeps the outcome of a run; <c>true</c> when this failure switched the flow off (2.29).</summary>
    public bool Ran(AutomationRunStatus status, string? error, DateTimeOffset now)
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
        }
        else if (status == AutomationRunStatus.Failed && ++ConsecutiveFailures >= FailureLimit)
        {
            Enabled = false;
            DisabledByFailures = true;
            return true;
        }

        return false;
    }

    private static string? Cut(string? text) => text is { Length: > MaxErrorLength } ? text[..MaxErrorLength] : text;
}

using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

public sealed record AutomationView(
    Guid Id, string Scope, Guid? HouseholdId, Guid AuthorUserId, Guid EffectiveUserId, string Name, bool Enabled, string ApprovalStatus,
    string? ApprovalReason, FlowTrigger Trigger, FlowCondition? Condition, IReadOnlyList<FlowAction> Actions,
    IReadOnlyList<FlowAction> ElseActions, bool DisabledByFailures, DateTimeOffset? LastRunAt, string? LastRunStatus, string? LastError,
    DateTimeOffset UpdatedAt)
{
    public static AutomationView Of(Automation a, AutomationRun? last = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        var actions = a.Actions;
        return new AutomationView(
            a.Id, a.Scope.ToString(), a.HouseholdId, a.AuthorUserId, a.EffectiveUserId, a.Name, a.Enabled, a.ApprovalStatus.ToString(),
            a.ApprovalReason, a.Trigger, a.Condition, actions.Then, actions.Else, a.DisabledByFailures, a.LastRunAt,
            last?.Status.ToString(), a.LastError, a.UpdatedAt);
    }
}

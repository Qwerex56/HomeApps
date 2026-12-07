using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

public sealed record AutomationView(
    Guid Id, string Scope, Guid? HouseholdId, Guid AuthorUserId, Guid EffectiveUserId, string Name, string Kind, bool Enabled,
    string ApprovalStatus, string? ApprovalReason, AutomationGraph Graph, bool AllowMembersToRun, bool AllowGuests,
    bool DisabledByFailures, DateTimeOffset? LastRunAt, string? LastRunStatus, string? LastError, DateTimeOffset UpdatedAt)
{
    public static AutomationView Of(Automation a, AutomationRun? last = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new AutomationView(
            a.Id, a.Scope.ToString(), a.HouseholdId, a.AuthorUserId, a.EffectiveUserId, a.Name, a.Kind.ToString(), a.Enabled,
            a.ApprovalStatus.ToString(), a.ApprovalReason, a.Graph, a.AllowMembersToRun, a.AllowGuests, a.DisabledByFailures,
            a.LastRunAt, last?.Status.ToString(), a.LastError, a.UpdatedAt);
    }
}

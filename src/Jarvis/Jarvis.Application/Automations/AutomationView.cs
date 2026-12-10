using HomeApps.Contracts.Households;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

public sealed record AutomationView(
    Guid Id, string Scope, Guid? HouseholdId, Guid AuthorUserId, Guid EffectiveUserId, string Name, string Kind, bool Enabled,
    string ApprovalStatus, string? ApprovalReason, AutomationGraph Graph, bool AllowMembersToRun, bool AllowGuests,
    bool DisabledByFailures, DateTimeOffset? LastRunAt, string? LastRunStatus, string? LastError, DateTimeOffset UpdatedAt, bool CanRun, bool CanEdit)
{
    /// <summary>Filled in by the list, for those who may edit (2.28).</summary>
    public IReadOnlyList<AutomationWarning> Warnings { get; init; } = [];

    /// <summary>
    /// Someone who may only run it gets the trigger (the parameters to ask for) and not the rest of the flow, which may
    /// name webhook addresses and people.
    /// </summary>
    public static AutomationView Of(Automation a, Guid userId, HouseholdRole? role, AutomationRun? last = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        var canEdit = AutomationPermissions.CanEdit(a, userId, role);
        var graph = a.Graph;
        if (!canEdit)
        {
            graph = new AutomationGraph(graph.Version, [graph.ManualNode() ?? graph.TriggerNode!], []);
        }

        return new AutomationView(
            a.Id, a.Scope.ToString(), a.HouseholdId, a.AuthorUserId, a.EffectiveUserId, a.Name, a.Kind.ToString(), a.Enabled,
            a.ApprovalStatus.ToString(), a.ApprovalReason, graph, a.AllowMembersToRun, a.AllowGuests, a.DisabledByFailures,
            a.LastRunAt, last?.Status.ToString(), canEdit ? a.LastError : null, a.UpdatedAt,
            AutomationPermissions.CanRun(a, userId, role), canEdit);
    }
}

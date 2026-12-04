using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Actions.ListActionLog;

/// <summary>
/// household-events 2.23: the action log. Without a household the person's own calls; in a household a Member sees their
/// own there, an admin also what its automations did. Nobody reads another's JARVIS calls.
/// </summary>
public sealed record ListActionLogQuery(Guid UserId, Guid? HouseholdId, int? Limit) : IQuery<IReadOnlyList<ActionLogView>>;

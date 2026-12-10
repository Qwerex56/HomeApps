using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.ListAutomations;

/// <summary>household-events 2.26: without a household the person's account automations; in one, admins see all, a Member their own and what they may run, a Guest what is for guests.</summary>
public sealed record ListAutomationsQuery(Guid UserId, Guid? HouseholdId, string? Kind = null) : IQuery<IReadOnlyList<AutomationView>>;

using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.FindManual;

/// <summary>
/// automations 2.7: which manual automation a person means, by id or by name. <paramref name="OnlyHouseholdId"/> keeps a
/// household satellite in its household.
/// </summary>
public sealed record FindManualQuery(Guid UserId, Guid? AutomationId, string? Name, Guid? HouseholdId, Guid? OnlyHouseholdId)
    : IQuery<FoundAutomation>;

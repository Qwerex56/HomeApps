using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.GetCatalog;

/// <summary>household-events 2.18: what a person may build with, in a household or on their account.</summary>
public sealed record GetCatalogQuery(Guid UserId, Guid? HouseholdId, string? Kind = null) : IQuery<AutomationCatalogView>;

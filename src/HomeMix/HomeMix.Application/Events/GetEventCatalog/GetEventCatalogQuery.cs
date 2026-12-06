using HomeApps.BuildingBlocks.Application.Messaging;

namespace HomeMix.Application.Events.GetEventCatalog;

/// <summary>
/// household-events 2.18: what the add-ons of a household and/or of an account may announce. For JARVIS as a service,
/// which has already checked what its caller may see.
/// </summary>
public sealed record GetEventCatalogQuery(Guid? HouseholdId, Guid? UserId) : IQuery<IReadOnlyList<AddonEventSchemaView>>;

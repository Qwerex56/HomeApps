using HomeApps.BuildingBlocks.Application.Messaging;

namespace Households.Application.Households.GetHouseholdName;

/// <summary>JARVIS asks what the household is called (the consent request to a member's computer names it). No actor: the Api authorizes the service client.</summary>
public sealed record GetHouseholdNameQuery(Guid HouseholdId) : IQuery<HouseholdNameView>;

namespace HomeApps.Contracts.Households;

/// <summary>household-events 2.7: someone made an invite to the household. It never carries the code or link, nor anyone's email.</summary>
public sealed record InviteCreated(
    Guid HouseholdId, Guid InviteId, Guid CreatedBy, HouseholdRole Role, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt) : IIntegrationEvent;

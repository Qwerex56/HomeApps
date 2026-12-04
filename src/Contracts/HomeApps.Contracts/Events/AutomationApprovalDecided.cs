namespace HomeApps.Contracts.Events;

/// <summary>
/// household-events 2.27: a waiting request is over (approved, rejected or withdrawn): channels update their cards.
/// </summary>
public sealed record AutomationApprovalDecided(
    Guid AutomationId,
    Guid HouseholdId,
    bool Approved,
    Guid DecidedByUserId,
    string? Reason,
    DateTimeOffset DecidedAt) : IIntegrationEvent;

namespace HomeApps.Contracts.Events;

/// <summary>
/// household-events 2.27: a person decided on a channel's card. JARVIS checks that they are an admin of the household and
/// that the request still waits, then answers with <see cref="AutomationApprovalDecided"/>.
/// </summary>
public sealed record AutomationApprovalSubmitted(
    Guid AutomationId,
    Guid HouseholdId,
    Guid DecidedByUserId,
    bool Approved,
    string? Reason,
    DateTimeOffset SubmittedAt) : IIntegrationEvent;

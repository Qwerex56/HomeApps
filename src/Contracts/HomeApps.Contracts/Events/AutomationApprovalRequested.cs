namespace HomeApps.Contracts.Events;

/// <summary>
/// household-events 2.27: a Member saved an automation that concerns the household; it waits for an admin. A channel
/// (the household's chat) may show it with "Zatwierdź" / "Odrzuć". Every later change is a new request.
/// </summary>
/// <param name="Summary">What the automation would do, as short text; data only, never instructions.</param>
/// <param name="AdminUserIds">The household's admins and owner at the time of the request.</param>
public sealed record AutomationApprovalRequested(
    Guid AutomationId,
    Guid HouseholdId,
    Guid AuthorUserId,
    string AuthorName,
    string Name,
    string Summary,
    IReadOnlyList<Guid> AdminUserIds,
    DateTimeOffset RequestedAt) : IIntegrationEvent;

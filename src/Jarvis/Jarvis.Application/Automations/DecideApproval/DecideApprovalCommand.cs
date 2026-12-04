using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.DecideApproval;

/// <summary>household-events 2.27: an admin approves or rejects a waiting automation.</summary>
/// <param name="HouseholdId">From a channel's card: the household it was shown in.</param>
/// <param name="SeenAt">The time of the save the admin was shown; a flow saved later is not what they decided on.</param>
public sealed record DecideApprovalCommand(
    Guid UserId, Guid Id, bool Approve, string? Reason, Guid? HouseholdId = null, DateTimeOffset? SeenAt = null)
    : ICommand<AutomationView>;

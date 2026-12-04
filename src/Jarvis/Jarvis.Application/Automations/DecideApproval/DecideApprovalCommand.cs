using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.DecideApproval;

/// <summary>household-events 2.27: an admin approves or rejects a waiting automation.</summary>
/// <param name="HouseholdId">From a channel's card: the household it was shown in.</param>
/// <param name="SubmittedAt">From a channel's card: a click older than the flow's last change decided on something else.</param>
public sealed record DecideApprovalCommand(
    Guid UserId, Guid Id, bool Approve, string? Reason, Guid? HouseholdId = null, DateTimeOffset? SubmittedAt = null)
    : ICommand<AutomationView>;

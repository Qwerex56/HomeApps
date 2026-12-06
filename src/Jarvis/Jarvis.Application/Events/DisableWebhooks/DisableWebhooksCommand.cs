using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Events.DisableWebhooks;

/// <summary>
/// household-events 2.17, D5: access ended. Disables the webhooks of a session, of a person (in one household when both
/// are given) or of a whole household.
/// </summary>
public sealed record DisableWebhooksCommand(Guid? SessionId = null, Guid? UserId = null, Guid? HouseholdId = null) : ICommand;

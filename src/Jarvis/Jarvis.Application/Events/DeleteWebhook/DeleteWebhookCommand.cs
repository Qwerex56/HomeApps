using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Events.DeleteWebhook;

/// <summary>The person, or the app session that registered it (<paramref name="SessionId"/>), removes a webhook.</summary>
public sealed record DeleteWebhookCommand(Guid UserId, Guid? SessionId, Guid WebhookId) : ICommand;

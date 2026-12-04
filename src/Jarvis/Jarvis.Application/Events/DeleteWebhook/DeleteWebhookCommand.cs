using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Events.DeleteWebhook;

/// <summary>The person, or the app that registered it (<paramref name="ClientId"/>), removes a webhook.</summary>
public sealed record DeleteWebhookCommand(Guid UserId, string? ClientId, Guid WebhookId) : ICommand;

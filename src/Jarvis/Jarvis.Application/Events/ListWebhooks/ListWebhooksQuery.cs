using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Events.ListWebhooks;

/// <summary>household-events 2.15: the webhooks an app's session registered for a person.</summary>
public sealed record ListWebhooksQuery(Guid UserId, Guid SessionId) : IQuery<IReadOnlyList<WebhookView>>;

using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Events.ListWebhooks;

/// <summary>household-events 2.15: the webhooks an app registered for a person.</summary>
public sealed record ListWebhooksQuery(Guid UserId, string ClientId) : IQuery<IReadOnlyList<WebhookView>>;

using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Events.ListWebhooks;

internal sealed class ListWebhooksHandler(IEventWebhookRepository webhooks)
    : IQueryHandler<ListWebhooksQuery, IReadOnlyList<WebhookView>>
{
    public async Task<Result<IReadOnlyList<WebhookView>>> Handle(ListWebhooksQuery query, CancellationToken cancellationToken) =>
        (await webhooks.ListAsync(query.UserId, query.SessionId, cancellationToken)).Select(w => WebhookView.Of(w)).ToList();
}

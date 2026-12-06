using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.FindWebhooksForEvent;

internal sealed class FindWebhooksForEventHandler(IEventWebhookRepository webhooks)
    : IQueryHandler<FindWebhooksForEventQuery, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(FindWebhooksForEventQuery query, CancellationToken cancellationToken)
    {
        var e = query.Event;
        var account = e.Scope == nameof(EventScope.Account);
        if ((account ? e.UserId : e.HouseholdId) is not { } owner)
        {
            return Array.Empty<Guid>();
        }

        var found = await webhooks.ListEnabledAsync(account ? EventScope.Account : EventScope.Household, owner, cancellationToken);
        return found.Where(w => w.Wants(e.Scope, e.HouseholdId, e.UserId, e.Type, e.IsLocation)).Select(w => w.Id).ToList();
    }
}

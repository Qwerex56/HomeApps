using HomeApps.Contracts.Accounts;
using HomeApps.Contracts.Auth;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events.DisableWebhooks;
using MassTransit;
using MediatR;

namespace Jarvis.Infrastructure.Events;

/// <summary>household-events 2.17, D5: when a connected app or its person loses access, streams end and webhooks stop.</summary>
public sealed class WebhookAccessConsumer(ISender sender, IEventStreamRegistry streams) :
    IConsumer<AppSessionRevoked>,
    IConsumer<MemberLeft>,
    IConsumer<HouseholdArchived>,
    IConsumer<UserDisabled>
{
    public Task Consume(ConsumeContext<AppSessionRevoked> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        streams.RevokeSession(context.Message.SessionId);
        return sender.Send(new DisableWebhooksCommand(SessionId: context.Message.SessionId), context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MemberLeft> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return sender.Send(new DisableWebhooksCommand(UserId: m.UserId, HouseholdId: m.HouseholdId), context.CancellationToken);
    }

    public Task Consume(ConsumeContext<HouseholdArchived> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return sender.Send(new DisableWebhooksCommand(HouseholdId: context.Message.HouseholdId), context.CancellationToken);
    }

    public Task Consume(ConsumeContext<UserDisabled> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return sender.Send(new DisableWebhooksCommand(UserId: context.Message.UserId), context.CancellationToken);
    }
}

using HomeApps.Contracts.Events;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.FindWebhooksForEvent;
using MassTransit;
using MediatR;

namespace Jarvis.Infrastructure.Events;

/// <summary>household-events 2.15: a recorded event is queued for the webhooks that asked for it.</summary>
public sealed class WebhookEventsConsumer(ISender sender, IWebhookQueue queue) : IConsumer<BusEventRecorded>
{
    public async Task Consume(ConsumeContext<BusEventRecorded> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var busEvent = new BusEventView(
            m.EventId, m.Scope, m.HouseholdId, m.UserId, m.Source, m.Type, m.Summary, m.Visibility, m.IsLocation, m.OccurredAt,
            BusEventView.Parse(m.DataJson));
        var found = await sender.Send(new FindWebhooksForEventQuery(busEvent), context.CancellationToken);
        foreach (var webhookId in found.ValueOrDefault ?? [])
        {
            queue.Enqueue(webhookId, busEvent);
        }
    }
}

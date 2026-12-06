using HomeApps.Contracts.Events;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using MassTransit;

namespace Jarvis.Infrastructure.Events;

/// <summary>household-events 2.11: what the bus recorded (published after its commit) goes to the open streams.</summary>
public sealed class LiveEventsConsumer(IEventStreamRegistry streams) : IConsumer<BusEventRecorded>
{
    public Task Consume(ConsumeContext<BusEventRecorded> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return streams.PublishAsync(
            new BusEventView(
                m.EventId, m.Scope, m.HouseholdId, m.UserId, m.Source, m.Type, m.Summary, m.Visibility, m.IsLocation, m.OccurredAt,
                BusEventView.Parse(m.DataJson)),
            context.CancellationToken);
    }
}

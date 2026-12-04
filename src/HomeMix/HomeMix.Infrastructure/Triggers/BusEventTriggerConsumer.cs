using System.Text.Json;
using HomeApps.Contracts.Events;
using HomeMix.Application.Triggers;
using MassTransit;

namespace HomeMix.Infrastructure.Triggers;

/// <summary>JARVIS recorded an event on the bus: the add-ons that listen to it run their <c>bus</c> triggers (household-events 2.10).</summary>
public sealed class BusEventTriggerConsumer(TriggerDispatcher dispatcher) : IConsumer<BusEventRecorded>
{
    public async Task Consume(ConsumeContext<BusEventRecorded> context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var m = context.Message;
        using var data = m.DataJson is null ? null : JsonDocument.Parse(m.DataJson);
        await dispatcher.DispatchAsync(
            new BusEventTriggerOccurrence(
                m.EventId, m.Scope == "Household", m.HouseholdId, m.UserId, m.Source, m.Type, m.Summary, m.Visibility,
                data?.RootElement.Clone(), m.OccurredAt, m.CorrelationDepth),
            context.CancellationToken);
    }
}

using HomeApps.Contracts.Devices;
using HomeApps.Contracts.Events;
using Jarvis.Application.Automations;
using Jarvis.Application.Events;
using Jarvis.Infrastructure.Events;
using MassTransit;

namespace Jarvis.Infrastructure.Automations;

/// <summary>household-events 2.19: what the bus recorded, and the device states it never records (2.5), reach the automations.</summary>
public sealed class AutomationEventConsumer(AutomationExecutor executor) : IConsumer<BusEventRecorded>, IConsumer<DeviceStateChanged>
{
    public Task Consume(ConsumeContext<BusEventRecorded> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return executor.HandleAsync(
            new AutomationSignal(
                m.EventId, m.Scope, m.HouseholdId, m.UserId, m.Source, m.Type, m.Summary, m.Visibility, m.IsLocation, m.OccurredAt,
                BusEventView.Parse(m.DataJson), m.CorrelationAutomationId, m.CorrelationDepth),
            context.CancellationToken);
    }

    public Task Consume(ConsumeContext<DeviceStateChanged> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var change = DeviceEventsConsumer.View(m);
        return executor.HandleAsync(
            new AutomationSignal(
                context.MessageId ?? Guid.CreateVersion7(), change.Scope, change.HouseholdId, null, change.Source, change.Type,
                change.Summary, change.Visibility, change.IsLocation, change.OccurredAt, change.Data),
            context.CancellationToken);
    }
}

using HomeApps.Contracts.Events;
using MassTransit;

namespace HomeMix.Infrastructure.Triggers;

/// <summary>Events of one household or account are handled in turn, so their runs never overlap.</summary>
public sealed class BusEventTriggerConsumerDefinition : ConsumerDefinition<BusEventTriggerConsumer>
{
    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<BusEventTriggerConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(consumerConfigurator);
        consumerConfigurator.Message<BusEventRecorded>(m => m.UsePartitioner(16, c => c.Message.HouseholdId ?? c.Message.UserId ?? Guid.Empty));
    }
}

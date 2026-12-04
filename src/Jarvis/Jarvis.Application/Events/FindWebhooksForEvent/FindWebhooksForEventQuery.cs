using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Events.FindWebhooksForEvent;

/// <summary>household-events 2.15: the webhooks that asked for a recorded event.</summary>
public sealed record FindWebhooksForEventQuery(BusEventView Event) : IQuery<IReadOnlyList<Guid>>;

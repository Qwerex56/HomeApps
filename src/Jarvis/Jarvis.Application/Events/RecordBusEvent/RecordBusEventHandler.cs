using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Events;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.RecordBusEvent;

internal sealed class RecordBusEventHandler(IBusEventRepository events, IEventBus bus, TimeProvider time)
    : ICommandHandler<RecordBusEventCommand>
{
    public async Task<Result> Handle(RecordBusEventCommand command, CancellationToken cancellationToken)
    {
        if (command.SourceMessageId is { } messageId && await events.IsRecordedAsync(command.Source, messageId, cancellationToken))
        {
            return Result.Ok();
        }

        var recorded = BusEvent.Record(
            command.Scope, command.HouseholdId, command.UserId, command.Source, command.Type, command.Summary,
            command.Visibility, command.IsLocation, command.DataJson, command.OccurredAt, time.GetUtcNow(),
            command.SourceMessageId);
        events.Add(recorded);
        await bus.PublishAsync(
            new BusEventRecorded(
                recorded.Id, recorded.Scope.ToString(), recorded.HouseholdId, recorded.UserId, recorded.Source, recorded.Type,
                recorded.Summary, recorded.Visibility.ToString(), recorded.IsLocation, recorded.OccurredAt, recorded.DataJson, command.CorrelationAutomationId, command.CorrelationDepth),
            cancellationToken);
        return Result.Ok();
    }
}

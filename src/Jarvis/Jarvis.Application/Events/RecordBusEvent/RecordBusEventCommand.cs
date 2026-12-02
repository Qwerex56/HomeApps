using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.RecordBusEvent;

/// <summary>household-events 2.1: a source's fact goes into the history and is announced as <c>BusEventRecorded</c>.</summary>
public sealed record RecordBusEventCommand(
    EventScope Scope,
    Guid? HouseholdId,
    Guid? UserId,
    string Source,
    string Type,
    string Summary,
    EventVisibility Visibility,
    DateTimeOffset OccurredAt,
    string? DataJson = null,
    bool IsLocation = false) : ICommand;

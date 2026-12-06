using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Events.ListBusEvents;

/// <summary>
/// household-events 2.4: the history a person may read, oldest first. With <see cref="Since"/> (the id of the last event
/// seen) the next <see cref="Limit"/> after it, without it the newest <see cref="Limit"/>. The values come as the query
/// string has them.
/// </summary>
public sealed record ListBusEventsQuery(
    Guid UserId, string? Scope = null, string? HouseholdId = null, string? Since = null, int? Limit = null,
    ExternalGrant? Grant = null)
    : IQuery<IReadOnlyList<BusEventView>>
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;
}

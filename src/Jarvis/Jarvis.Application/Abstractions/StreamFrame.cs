using Jarvis.Application.Events;

namespace Jarvis.Application.Abstractions;

/// <summary>One server-sent event of the live stream: <c>bus_event</c> (with the event's id) or the live-only <c>device_state</c>.</summary>
public sealed record StreamFrame(string Event, BusEventView Data)
{
    public const string BusEvent = "bus_event";
    public const string DeviceState = "device_state";
}

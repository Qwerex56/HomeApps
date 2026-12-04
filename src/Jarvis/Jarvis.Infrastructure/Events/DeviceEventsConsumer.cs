using System.Text.Json;
using HomeApps.Contracts.Devices;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Domain.Events;
using MassTransit;

namespace Jarvis.Infrastructure.Events;

/// <summary>household-events 2.5: a device's state change reaches the open streams and is never recorded.</summary>
public sealed class DeviceEventsConsumer(IEventStreamRegistry streams) : IConsumer<DeviceStateChanged>
{
    public Task Consume(ConsumeContext<DeviceStateChanged> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var data = new Dictionary<string, object?>();
        try
        {
            if (BusEventView.Parse(m.Changed) is { ValueKind: JsonValueKind.Object } changed)
            {
                foreach (var field in changed.EnumerateObject())
                {
                    data[field.Name] = field.Value;
                }
            }
        }
        catch (JsonException)
        {
            // The change is announced without values that cannot be read.
        }

        data["deviceId"] = m.DeviceId;
        return streams.PublishLiveAsync(
            new BusEventView(
                null, nameof(EventScope.Household), m.HouseholdId, null, "devices", "device.state",
                $"{m.Device?.Name ?? m.Slug}: zmiana stanu", nameof(EventVisibility.Member), false, m.At,
                JsonSerializer.SerializeToElement(data)),
            context.CancellationToken);
    }
}

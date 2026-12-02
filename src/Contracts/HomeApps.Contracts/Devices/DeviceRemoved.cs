namespace HomeApps.Contracts.Devices;

/// <summary>
/// household-events 2.7: a device of a household is gone (removed by a person, or with its erased owner). A new pairing
/// code does not send it. A satellite's removal also sends <see cref="HouseholdDeviceUnpaired"/>.
/// </summary>
public sealed record DeviceRemoved(Guid HouseholdId, Guid DeviceId, string Name, DateTimeOffset RemovedAt) : IIntegrationEvent;

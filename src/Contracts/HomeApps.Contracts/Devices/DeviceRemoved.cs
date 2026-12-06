namespace HomeApps.Contracts.Devices;

/// <summary>household-events 2.7: a household device was removed by a person. A new pairing code does not send it.</summary>
public sealed record DeviceRemoved(Guid HouseholdId, Guid DeviceId, string Name, DateTimeOffset RemovedAt) : IIntegrationEvent;

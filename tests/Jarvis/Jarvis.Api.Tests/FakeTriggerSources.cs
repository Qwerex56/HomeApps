using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Tests;

internal sealed class FakeTriggerSources : ITriggerSources
{
    public List<DeviceTriggers> Devices { get; } = [];

    public List<AddonEventType> Addons { get; } = [];

    public Task<IReadOnlyList<DeviceTriggers>> DevicesAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DeviceTriggers>>(Devices);

    public Task<IReadOnlyList<AddonEventType>> AddonsAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AddonEventType>>(Addons);
}

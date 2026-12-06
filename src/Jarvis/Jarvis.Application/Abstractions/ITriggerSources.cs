namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.18: what devices, add-ons and plugins say they announce; a source that does not answer is left out.</summary>
public interface ITriggerSources
{
    Task<IReadOnlyList<DeviceTriggers>> DevicesAsync(Guid householdId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AddonEventType>> AddonsAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken);
}

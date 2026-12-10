namespace Jarvis.Application.Abstractions;

/// <summary>automations 2.28: what devices, add-ons and plugins describe, cached for a few minutes per household or account and person.</summary>
public interface IKnownTriggers
{
    Task<IReadOnlyList<KnownTrigger>> ListAsync(Guid? householdId, Guid userId, CancellationToken cancellationToken);
}

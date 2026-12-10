using Jarvis.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Infrastructure.Automations;

/// <summary>The sources' described events for the list's warnings, kept 5 minutes so listing does not ask them each time.</summary>
internal sealed class CachedKnownTriggers(ITriggerSources sources, IMemoryCache cache) : IKnownTriggers
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<KnownTrigger>> ListAsync(Guid? householdId, Guid userId, CancellationToken cancellationToken)
    {
        var key = (nameof(CachedKnownTriggers), householdId, userId);
        if (cache.TryGetValue(key, out IReadOnlyList<KnownTrigger>? cached))
        {
            return cached!;
        }

        var known = new List<KnownTrigger>();
        if (householdId is { } household)
        {
            foreach (var device in await sources.DevicesAsync(household, userId, cancellationToken))
            {
                known.Add(new KnownTrigger("devices", "device.state", device.DeviceId, device.Name, device.SourceVersion, device.Fields));
            }
        }

        var kind = householdId is null ? "User" : "Household";
        known.AddRange((await sources.AddonsAsync(householdId, householdId is null ? userId : null, cancellationToken))
            .Where(a => a.TargetKind == kind)
            .Select(a => new KnownTrigger(a.Source, a.Type, null, a.SourceName, a.SourceVersion, a.Fields)));
        cache.Set<IReadOnlyList<KnownTrigger>>(key, known, Lifetime);
        return known;
    }
}

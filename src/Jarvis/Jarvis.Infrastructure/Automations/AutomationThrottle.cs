using Jarvis.Application.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Infrastructure.Automations;

/// <summary>household-events D8: 5 runs a minute per automation, and 10 seconds between two changes of the same target.</summary>
internal sealed class AutomationThrottle(IMemoryCache cache, TimeProvider time) : IAutomationThrottle
{
    internal const int RunsPerMinute = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(10);
    private readonly Lock _gate = new();

    public bool TryRun(Guid automationId)
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            // Kept in the cache, so what is idle or deleted goes on its own.
            var key = (nameof(AutomationThrottle), automationId);
            if (!cache.TryGetValue(key, out Queue<DateTimeOffset>? recent) || recent is null)
            {
                recent = cache.Set(key, new Queue<DateTimeOffset>(), new MemoryCacheEntryOptions { SlidingExpiration = Window });
            }

            while (recent.TryPeek(out var at) && now - at >= Window)
            {
                recent.Dequeue();
            }

            if (recent.Count >= RunsPerMinute)
            {
                return false;
            }

            recent.Enqueue(now);
            return true;
        }
    }

    public bool TryChange(Guid automationId, string target)
    {
        var key = (nameof(AutomationThrottle), automationId, target);
        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (cache.TryGetValue(key, out DateTimeOffset until) && until > now)
            {
                return false;
            }

            cache.Set(key, now + Cooldown, Cooldown);
            return true;
        }
    }
}

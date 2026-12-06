using System.Collections.Concurrent;

namespace HomeMix.Application.Events;

/// <summary>At most <see cref="PerMinute"/> announced events per installation in any minute (household-events 2.8); in memory.</summary>
public sealed class AddonEventLimiter(TimeProvider time)
{
    public const int PerMinute = 60;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, Queue<DateTimeOffset>> _events = new();

    /// <summary>Counts an event and returns <c>null</c>, or counts nothing and returns how long to wait.</summary>
    public TimeSpan? TryAcquire(Guid installationId)
    {
        var now = time.GetUtcNow();
        var events = _events.GetOrAdd(installationId, _ => new Queue<DateTimeOffset>());
        lock (events)
        {
            while (events.Count > 0 && now - events.Peek() >= Window)
            {
                events.Dequeue();
            }

            if (events.Count >= PerMinute)
            {
                return events.Peek() + Window - now;
            }

            events.Enqueue(now);
            return null;
        }
    }
}

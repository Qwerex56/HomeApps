using Jarvis.Application.Events;

namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.3, 2.11: the open live streams of this instance.</summary>
public interface IEventStreamRegistry
{
    /// <summary>With a <paramref name="grant"/> the stream is a connected app's and gets only what it allows too.</summary>
    IEventSubscription Subscribe(Guid userId, ExternalGrant? grant = null);

    /// <summary>household-events 2.17: ends a connected app's streams and refuses its still valid tokens.</summary>
    void RevokeSession(Guid sessionId);

    bool IsSessionRevoked(Guid sessionId);

    /// <summary>A recorded event goes to everyone who may see it now.</summary>
    Task PublishAsync(BusEventView busEvent, CancellationToken cancellationToken);

    /// <summary>A change that has no history (2.5): whoever cannot be checked right now misses it.</summary>
    Task PublishLiveAsync(BusEventView change, CancellationToken cancellationToken);

    /// <summary>Ends the person's streams at once; they may connect again and are checked anew.</summary>
    void Evict(Guid userId);

    void EvictAll();

    /// <summary>Ends the person's streams and refuses new ones while a token issued before may still be valid.</summary>
    void Block(Guid userId);

    void Unblock(Guid userId);

    bool IsBlocked(Guid userId);
}

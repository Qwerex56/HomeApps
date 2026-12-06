using System.Collections.Concurrent;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Domain.Events;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// The open streams of this instance, in memory. Each event is checked against the receiver's role at the moment it is
/// sent (household-events 2.3), so nothing is decided once at connect time.
/// </summary>
internal sealed class EventStreamRegistry(IHouseholdRoles roles, TimeProvider time) : IEventStreamRegistry
{
    /// <summary>At least as long as an access token lives.</summary>
    internal static readonly TimeSpan BlockLifetime = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<EventSubscription, byte> _subscriptions = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _blocked = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _revokedSessions = new();

    public IEventSubscription Subscribe(Guid userId, ExternalGrant? grant = null)
    {
        var subscription = new EventSubscription(userId, s => _subscriptions.TryRemove(s, out _), grant);
        _subscriptions[subscription] = 0;

        // A block that came between the caller's check and here must not be missed.
        if (IsBlocked(userId) || (grant is not null && IsSessionRevoked(grant.SessionId)))
        {
            subscription.Close();
        }

        return subscription;
    }

    public Task PublishAsync(BusEventView busEvent, CancellationToken cancellationToken) =>
        SendAsync(new StreamFrame(StreamFrame.BusEvent, busEvent), history: true, cancellationToken);

    public Task PublishLiveAsync(BusEventView change, CancellationToken cancellationToken) =>
        SendAsync(new StreamFrame(StreamFrame.DeviceState, change), history: false, cancellationToken);

    public void Evict(Guid userId)
    {
        foreach (var subscription in _subscriptions.Keys.Where(s => s.UserId == userId))
        {
            subscription.Close();
        }
    }

    public void EvictAll()
    {
        foreach (var subscription in _subscriptions.Keys)
        {
            subscription.Close();
        }
    }

    public void Block(Guid userId)
    {
        _blocked[userId] = time.GetUtcNow() + BlockLifetime;
        Evict(userId);
    }

    public void Unblock(Guid userId) => _blocked.TryRemove(userId, out _);

    public bool IsBlocked(Guid userId) => _blocked.TryGetValue(userId, out var until) && until > time.GetUtcNow();

    public void RevokeSession(Guid sessionId)
    {
        _revokedSessions[sessionId] = time.GetUtcNow() + BlockLifetime;
        foreach (var subscription in _subscriptions.Keys.Where(s => s.Grant?.SessionId == sessionId))
        {
            subscription.Close();
        }
    }

    public bool IsSessionRevoked(Guid sessionId) => _revokedSessions.TryGetValue(sessionId, out var until) && until > time.GetUtcNow();

    private async Task SendAsync(StreamFrame frame, bool history, CancellationToken cancellationToken)
    {
        var data = frame.Data;
        var account = data.Scope == nameof(EventScope.Account);
        if (!Enum.TryParse<EventVisibility>(data.Visibility, out var visibility))
        {
            return;
        }

        foreach (var subscription in _subscriptions.Keys)
        {
            if (subscription.Grant is { } grant && !grant.Allows(account, data.HouseholdId, data.IsLocation))
            {
                continue;
            }

            if (account)
            {
                if (data.UserId == subscription.UserId)
                {
                    subscription.Write(frame, history);
                }

                continue;
            }

            if (data.HouseholdId is not { } householdId)
            {
                continue;
            }

            try
            {
                var role = await roles.GetRoleAsync(householdId, subscription.UserId, cancellationToken);
                if (EventAudience.CanSee(role, visibility, data.IsLocation))
                {
                    subscription.Write(frame, history);
                }
            }
            catch (HouseholdRolesUnavailableException) when (history)
            {
                // Skipping it would lose it: the reader reconnects from the last event it got and catches up.
                subscription.Close();
            }
            catch (HouseholdRolesUnavailableException)
            {
                // A live-only change has nothing to catch up from.
            }
        }
    }
}

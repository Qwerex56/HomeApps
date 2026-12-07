using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json.Nodes;
using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.ModelLink;

/// <summary>Which person's computer is connected on <c>/jarvis/model-link</c>, and the tunnel through it (jarvis-model-per-scope 2.12, 4.3).</summary>
public sealed class DesktopModelRegistry : IDesktopPresence, IDesktopModelTunnel
{
    private readonly ConcurrentDictionary<Guid, DesktopModelConnection> _connections = new();

    /// <summary>A newer connection of the same person replaces the old one.</summary>
    public void Add(Guid userId, DesktopModelConnection connection)
    {
        while (true)
        {
            if (_connections.TryAdd(userId, connection))
            {
                return;
            }

            if (_connections.TryGetValue(userId, out var old) && _connections.TryUpdate(userId, connection, old))
            {
                _ = old.CloseAsync(WebSocketCloseStatus.PolicyViolation, "replaced");
                return;
            }
        }
    }

    /// <summary>Removes the entry only when it is still this connection (a quick reconnect must survive the old socket closing).</summary>
    public bool Remove(Guid userId, Guid connectionId) =>
        _connections.TryGetValue(userId, out var current) && current.Id == connectionId
        && _connections.TryRemove(new KeyValuePair<Guid, DesktopModelConnection>(userId, current));

    public bool IsConnected(Guid userId) => _connections.TryGetValue(userId, out var c) && c.IsOpen;

    public string? ModelName(Guid userId) => _connections.TryGetValue(userId, out var c) && c.IsOpen ? c.ModelName : null;

    public void Evict(Guid userId)
    {
        if (_connections.TryRemove(userId, out var connection))
        {
            _ = connection.CloseAsync(WebSocketCloseStatus.PolicyViolation, "evicted");
        }
    }

    public async Task NotifyConsentRequestAsync(Guid userId, Guid householdId, string householdName, CancellationToken cancellationToken)
    {
        if (!_connections.TryGetValue(userId, out var connection) || !connection.IsOpen)
        {
            return;
        }

        var frame = new JsonObject { ["type"] = "consent_request", ["householdId"] = householdId.ToString(), ["householdName"] = householdName };
        try
        {
            await connection.SendAsync(frame.ToJsonString(), cancellationToken);
        }
        catch (HttpRequestException)
        {
            // The computer just dropped; the notification still reaches the person.
        }
    }

    public IAsyncEnumerable<string> StreamAsync(Guid userId, string requestJson, CancellationToken cancellationToken) =>
        _connections.TryGetValue(userId, out var connection) && connection.IsOpen
            ? connection.StreamAsync(requestJson, cancellationToken)
            : throw new HttpRequestException("desktop_disconnected");
}

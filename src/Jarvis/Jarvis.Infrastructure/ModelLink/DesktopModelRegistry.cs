using System.Collections.Concurrent;
using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.ModelLink;

/// <summary>Which person's computer is connected on <c>/jarvis/model-link</c>, and the tunnel through it (jarvis-model-per-scope 2.12, 4.3).</summary>
public sealed class DesktopModelRegistry : IDesktopPresence, IDesktopModelTunnel
{
    private readonly ConcurrentDictionary<Guid, DesktopModelConnection> _connections = new();

    /// <summary>A newer connection of the same person replaces the old one.</summary>
    public void Add(Guid userId, DesktopModelConnection connection)
    {
        var old = default(DesktopModelConnection);
        _connections.AddOrUpdate(userId, connection, (_, existing) =>
        {
            old = existing;
            return connection;
        });
        if (old is not null)
        {
            _ = old.CloseAsync();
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
            _ = connection.CloseAsync();
        }
    }

    public IAsyncEnumerable<string> StreamAsync(Guid userId, string requestJson, CancellationToken cancellationToken) =>
        _connections.TryGetValue(userId, out var connection) && connection.IsOpen
            ? connection.StreamAsync(requestJson, cancellationToken)
            : throw new HttpRequestException("desktop_disconnected");
}

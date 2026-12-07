using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.Brain;

/// <summary>No computer is ever connected until the tunnel stage replaces this: the chain falls back at once.</summary>
internal sealed class NoDesktopModelTunnel : IDesktopModelTunnel
{
    // Not an iterator: the brain's own stream is, so the throw still surfaces on its first MoveNextAsync.
    public IAsyncEnumerable<string> StreamAsync(Guid userId, string requestJson, CancellationToken cancellationToken) =>
        throw new HttpRequestException("desktop_disconnected");
}

using System.Runtime.CompilerServices;
using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.Brain;

/// <summary>No computer is ever connected until the tunnel stage replaces this: the chain falls back at once.</summary>
internal sealed class NoDesktopModelTunnel : IDesktopModelTunnel
{
    public async IAsyncEnumerable<string> StreamAsync(Guid userId, string requestJson, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        throw new HttpRequestException("desktop_disconnected");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }
}

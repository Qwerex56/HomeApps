using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.Brain;

/// <summary>No computer is ever connected until the tunnel stage replaces this with the real registry.</summary>
internal sealed class NoDesktopPresence : IDesktopPresence
{
    public bool IsConnected(Guid userId) => false;

    public string? ModelName(Guid userId) => null;

    public void Evict(Guid userId)
    {
    }
}

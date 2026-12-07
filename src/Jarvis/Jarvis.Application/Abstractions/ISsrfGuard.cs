namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.15: outgoing calls to addresses people typed never reach the inside of the network.</summary>
public interface ISsrfGuard
{
    /// <summary>Whether the address is acceptable as written; what its name resolves to is checked when connecting.</summary>
    bool Allows(Uri url);

    /// <summary>As <see cref="Allows"/>, and the name is resolved now: no non-public address, nor this instance's own host or addresses.</summary>
    Task<bool> AllowsWithDnsAsync(Uri url, IReadOnlySet<string> selfHosts, IReadOnlySet<System.Net.IPAddress> selfIps, CancellationToken cancellationToken);
}

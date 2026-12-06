namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.15: outgoing calls to addresses people typed never reach the inside of the network.</summary>
public interface ISsrfGuard
{
    /// <summary>Whether the address is acceptable as written; what its name resolves to is checked when connecting.</summary>
    bool Allows(Uri url);
}

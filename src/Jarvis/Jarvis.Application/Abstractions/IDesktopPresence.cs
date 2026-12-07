namespace Jarvis.Application.Abstractions;

/// <summary>
/// Which person's computer is connected as a model right now (jarvis-model-per-scope 2.12). A tiny seam: the settings API
/// reads it, the real registry is <c>DesktopModelRegistry</c>.
/// </summary>
public interface IDesktopPresence
{
    bool IsConnected(Guid userId);

    /// <summary>The model name the computer announced in its hello frame, or <c>null</c>.</summary>
    string? ModelName(Guid userId);

    /// <summary>Drops the person's connection (account disabled or erased, access lost).</summary>
    void Evict(Guid userId);

    /// <summary>Tells the connected computer that a household asks for its model; nothing happens when it is not connected.</summary>
    Task NotifyConsentRequestAsync(Guid userId, Guid householdId, string householdName, CancellationToken cancellationToken);
}

namespace HomeMix.Domain.Installations;

/// <summary>What the installer accepted on the consent screen: capabilities, network origins and whether JARVIS may use it, and its events.</summary>
public sealed record Consent(IReadOnlyCollection<string> Capabilities, IReadOnlyCollection<string> Network, bool Jarvis)
{
    /// <summary>The event types the add-on may announce.</summary>
    public IReadOnlyCollection<string> Publishes { get; init; } = [];

    /// <summary>What the add-on may listen to, as <c>source:type</c>.</summary>
    public IReadOnlyCollection<string> Listens { get; init; } = [];
}

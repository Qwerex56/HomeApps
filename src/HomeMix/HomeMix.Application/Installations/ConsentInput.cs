using HomeMix.Domain.Installations;

namespace HomeMix.Application.Installations;

/// <summary>The consent screen's answer as it arrives in a request.</summary>
public sealed record ConsentInput(IReadOnlyList<string>? Capabilities, IReadOnlyList<string>? Network, bool Jarvis)
{
    public IReadOnlyList<string>? Publishes { get; init; }

    public IReadOnlyList<string>? Listens { get; init; }

    public Consent ToConsent() => new(Capabilities ?? [], Network ?? [], Jarvis) { Publishes = Publishes ?? [], Listens = Listens ?? [] };
}

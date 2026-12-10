using Jarvis.Domain.Events;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.18: how often a household's or an account's automations asked Jarvis on one day (UTC).</summary>
public sealed class JarvisAutomationUsage
{
    private JarvisAutomationUsage() { }

    public EventScope Scope { get; private set; }

    /// <summary>The household, or the person for the account scope.</summary>
    public Guid ScopeId { get; private set; }

    public DateOnly DateUtc { get; private set; }

    public int Count { get; private set; }

    /// <summary>What the calls of the server's model cost; a household's or account's own model is not counted.</summary>
    public decimal EstimatedCostUsd { get; private set; }
}

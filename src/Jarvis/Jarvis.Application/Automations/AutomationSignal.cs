using System.Text.Json;

namespace Jarvis.Application.Automations;

/// <summary>An event an automation may react to.</summary>
public sealed record AutomationSignal(
    Guid EventId, string Scope, Guid? HouseholdId, Guid? UserId, string Source, string Type, string Summary, string Visibility,
    bool IsLocation, DateTimeOffset OccurredAt, JsonElement? Data, Guid? CorrelationAutomationId = null, int Depth = 0,
    bool Satellite = false)
{
    /// <summary>The trigger nodes that fired; <c>null</c> for the flow's only one.</summary>
    public IReadOnlyList<string>? From { get; init; }
}

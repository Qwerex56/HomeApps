using System.Text.Json;
using System.Text.Json.Serialization;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events;

/// <summary>An event of the bus as a receiver reads it; <see cref="Id"/> is left out for a live-only change.</summary>
public sealed record BusEventView(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? Id,
    string Scope,
    Guid? HouseholdId,
    Guid? UserId,
    string Source,
    string Type,
    string Summary,
    string Visibility,
    bool IsLocation,
    DateTimeOffset OccurredAt,
    JsonElement? Data)
{
    public static BusEventView Of(BusEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new BusEventView(
            e.Id, e.Scope.ToString(), e.HouseholdId, e.UserId, e.Source, e.Type, e.Summary, e.Visibility.ToString(), e.IsLocation,
            e.OccurredAt, Parse(e.DataJson));
    }

    public static JsonElement? Parse(string? json) => string.IsNullOrWhiteSpace(json) ? null : JsonElement.Parse(json);
}

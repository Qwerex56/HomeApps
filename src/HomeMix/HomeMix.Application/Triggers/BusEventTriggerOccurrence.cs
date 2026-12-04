using System.Text.Json;

namespace HomeMix.Application.Triggers;

/// <summary>An event the household bus recorded, as the trigger dispatcher sees it (household-events 2.10).</summary>
/// <param name="HouseholdId">Set for a household's event.</param>
/// <param name="UserId">Whose account an account event is, or the person a household event is about.</param>
/// <param name="Visibility">The lowest who may see it, e.g. <c>Member</c> or <c>OwnerOnly</c>.</param>
/// <param name="Data">The event's fields, or <c>null</c>.</param>
/// <param name="CorrelationDepth">How many automations or triggers in a row led to it.</param>
public sealed record BusEventTriggerOccurrence(
    Guid EventId,
    bool IsHousehold,
    Guid? HouseholdId,
    Guid? UserId,
    string Source,
    string Type,
    string Summary,
    string Visibility,
    JsonElement? Data,
    DateTimeOffset At,
    int CorrelationDepth = 0);

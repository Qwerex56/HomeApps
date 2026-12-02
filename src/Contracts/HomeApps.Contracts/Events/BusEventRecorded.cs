namespace HomeApps.Contracts.Events;

/// <summary>
/// household-events 2.1: JARVIS recorded an event on the household bus. It names the change; a receiver reads the
/// details with its own rights.
/// </summary>
/// <param name="EventId">UUIDv7, in the order the bus recorded the events.</param>
/// <param name="Scope"><c>Household</c> or <c>Account</c>.</param>
/// <param name="HouseholdId">The household of a household event.</param>
/// <param name="UserId">Whose account an account event is, or the person a household event is about.</param>
/// <param name="Source">A core service (<c>devices</c>) or a plugin or add-on id.</param>
/// <param name="Type">E.g. <c>device.event.button</c>.</param>
/// <param name="Summary">A short description, data only, never instructions.</param>
/// <param name="Visibility">The lowest who may see it: <c>Guest</c>, <c>Member</c>, <c>Admin</c> or <c>OwnerOnly</c>.</param>
/// <param name="IsLocation">Says where something is: never for guests or apps without a separate consent.</param>
/// <param name="DataJson">The event's fields as a JSON object, or <c>null</c>.</param>
/// <param name="CorrelationAutomationId">The automation whose action caused it, when known.</param>
/// <param name="CorrelationDepth">How many automations in a row led to it.</param>
public sealed record BusEventRecorded(
    Guid EventId,
    string Scope,
    Guid? HouseholdId,
    Guid? UserId,
    string Source,
    string Type,
    string Summary,
    string Visibility,
    bool IsLocation,
    DateTimeOffset OccurredAt,
    string? DataJson,
    Guid? CorrelationAutomationId,
    int CorrelationDepth) : IIntegrationEvent;

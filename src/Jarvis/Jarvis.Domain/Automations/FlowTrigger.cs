namespace Jarvis.Domain.Automations;

/// <summary>household-events 2.19: the event an automation waits for.</summary>
/// <param name="Scope"><c>Household</c> or <c>Account</c>.</param>
/// <param name="Edge"><c>roseTo</c>, <c>fellTo</c>, <c>changed</c> or <c>any</c> (also when left out).</param>
public sealed record FlowTrigger(
    string Scope,
    string Source,
    string EventType,
    Guid? DeviceId = null,
    string? Field = null,
    string? Edge = null,
    FlowTimeWindow? TimeWindow = null);

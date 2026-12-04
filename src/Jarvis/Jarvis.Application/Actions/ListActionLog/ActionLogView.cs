namespace Jarvis.Application.Actions.ListActionLog;

public sealed record ActionLogView(
    Guid Id, string Tool, string Status, bool ReadOnly, DateTimeOffset CalledAt, Guid UserId, Guid? HouseholdId, string? Arguments,
    string? Result, Guid? AutomationId, string? AutomationName);

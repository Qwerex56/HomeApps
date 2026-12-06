namespace Jarvis.Application.Automations;

public sealed record AutomationRunView(Guid Id, string Status, string? Summary, string? Error, DateTimeOffset StartedAt, DateTimeOffset FinishedAt);

using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

public sealed record AutomationRunView(
    Guid Id, string Status, string? Summary, string? Error, DateTimeOffset StartedAt, DateTimeOffset FinishedAt,
    IReadOnlyList<RunStepRecord> Steps, Guid? TriggeredByUserId = null, string? TriggeredVia = null,
    Guid? ParentRunId = null, Guid? ParentAutomationId = null, string? ParentName = null);

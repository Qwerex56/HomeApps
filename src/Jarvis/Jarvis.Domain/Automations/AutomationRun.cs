namespace Jarvis.Domain.Automations;

/// <summary>household-events 2.29: one run of a flow for one event; the pair is unique, so a repeated message runs nothing twice.</summary>
public sealed class AutomationRun
{
    private AutomationRun() { }

    public Guid Id { get; private set; }

    public Guid AutomationId { get; private set; }

    public Guid TriggerEventId { get; private set; }

    public AutomationRunStatus Status { get; private set; }

    public string? Summary { get; private set; }

    public string? Error { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset FinishedAt { get; private set; }

    public static AutomationRun Record(
        Guid automationId, Guid triggerEventId, AutomationRunStatus status, string? summary, string? error,
        DateTimeOffset startedAt, DateTimeOffset finishedAt) => new()
    {
        Id = Guid.CreateVersion7(startedAt),
        AutomationId = automationId,
        TriggerEventId = triggerEventId,
        Status = status,
        Summary = Cut(summary),
        Error = Cut(error),
        StartedAt = startedAt,
        FinishedAt = finishedAt,
    };

    private static string? Cut(string? text) =>
        text is { Length: > Automation.MaxErrorLength } ? text[..Automation.MaxErrorLength] : text;
}

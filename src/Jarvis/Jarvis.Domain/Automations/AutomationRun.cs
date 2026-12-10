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

    /// <summary>The executed nodes, as JSON of <see cref="RunStepRecord"/>s.</summary>
    public string? StepsJson { get; private set; }

    public string? OutputsJson { get; private set; }

    public Guid? ParentRunId { get; private set; }

    public Guid? TriggeredByUserId { get; private set; }

    public string? TriggeredVia { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset FinishedAt { get; private set; }

    public static AutomationRun Record(
        Guid automationId, Guid triggerEventId, AutomationRunStatus status, string? summary, string? error,
        DateTimeOffset startedAt, DateTimeOffset finishedAt, IReadOnlyList<RunStepRecord>? steps = null,
        Guid? triggeredByUserId = null, string? triggeredVia = null,
        IReadOnlyDictionary<string, System.Text.Json.JsonElement>? outputs = null, Guid? parentRunId = null) => new()
    {
        Id = Guid.CreateVersion7(startedAt),
        AutomationId = automationId,
        TriggerEventId = triggerEventId,
        Status = status,
        Summary = Cut(summary),
        Error = Cut(error),
        StepsJson = steps is { Count: > 0 } ? System.Text.Json.JsonSerializer.Serialize(steps, FlowDefinition.Json) : null,
        OutputsJson = outputs is { Count: > 0 } ? System.Text.Json.JsonSerializer.Serialize(outputs, FlowDefinition.Json) : null,
        ParentRunId = parentRunId,
        TriggeredByUserId = triggeredByUserId,
        TriggeredVia = triggeredVia,
        StartedAt = startedAt,
        FinishedAt = finishedAt,
    };

    /// <summary>
    /// The outcome of a run that was written down before its blocks ran: a scene's, which the runs it calls point to.
    /// </summary>
    public void Finish(
        AutomationRunStatus status, string? summary, string? error, DateTimeOffset finishedAt, IReadOnlyList<RunStepRecord> steps,
        IReadOnlyDictionary<string, System.Text.Json.JsonElement>? outputs = null)
    {
        Status = status;
        Summary = Cut(summary);
        Error = Cut(error);
        StepsJson = steps is { Count: > 0 } ? System.Text.Json.JsonSerializer.Serialize(steps, FlowDefinition.Json) : null;
        OutputsJson = outputs is { Count: > 0 } ? System.Text.Json.JsonSerializer.Serialize(outputs, FlowDefinition.Json) : null;
        FinishedAt = finishedAt;
    }

    private static string? Cut(string? text) =>
        text is { Length: > Automation.MaxErrorLength } ? text[..Automation.MaxErrorLength] : text;
}

using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>What one node did. <paramref name="Port"/> is the way out a condition chose; others leave by <c>out</c>.</summary>
internal sealed record NodeExecutionResult(
    GraphNode Node, AutomationRunStatus Status, string? Summary, string? Error, TimeSpan Duration, string? Port = null, bool SkippedDryRun = false, bool DailyLimit = false)
{
    public Guid? ChildRunId { get; init; }

    public Guid? ChildAutomationId { get; init; }

    public RunStepRecord ToStep() =>
        RunStepRecord.Of(Node.Id, SkippedDryRun ? "SkippedDryRun" : Status.ToString(), (long)Duration.TotalMilliseconds, Summary, Error)
            with { ChildRunId = ChildRunId, ChildAutomationId = ChildAutomationId };
}

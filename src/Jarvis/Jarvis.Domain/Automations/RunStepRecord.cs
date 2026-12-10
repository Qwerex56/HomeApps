namespace Jarvis.Domain.Automations;

/// <summary>One executed node of a run (2.36). <paramref name="Summary"/> is cut to <see cref="MaxSummaryLength"/>.</summary>
public sealed record RunStepRecord(string NodeId, string Status, long DurationMs, string? Summary = null, string? Error = null,
    Guid? ChildRunId = null, Guid? ChildAutomationId = null)
{
    public const int MaxSummaryLength = 1024;

    public static RunStepRecord Of(string nodeId, string status, long durationMs, string? summary, string? error) =>
        new(nodeId, status, durationMs, Cut(summary), Cut(error));

    private static string? Cut(string? text) => text is { Length: > MaxSummaryLength } ? text[..MaxSummaryLength] : text;
}

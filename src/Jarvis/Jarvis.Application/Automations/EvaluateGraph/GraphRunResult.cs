using System.Text.Json;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.EvaluateGraph;

internal sealed record GraphRunResult(
    AutomationRunStatus Status, string? Summary, string? Error, IReadOnlyList<RunStepRecord> Steps,
    IReadOnlyDictionary<string, JsonElement> Outputs, bool OnlyDailyLimit = false);

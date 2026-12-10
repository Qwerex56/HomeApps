using System.Text.Json;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>automations 2.5: what a run started by a person did. <c>Outputs</c> stays empty until flows have an output block.</summary>
public sealed record AutomationRunResultView(
    Guid RunId, string Status, IReadOnlyDictionary<string, JsonElement> Outputs, IReadOnlyList<RunStepRecord> Steps, string? Error = null);

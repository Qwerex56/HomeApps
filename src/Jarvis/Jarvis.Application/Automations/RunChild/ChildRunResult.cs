using System.Text.Json;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.RunChild;

/// <summary>How a called automation went; <paramref name="RunId"/> is <c>null</c> when nothing of it was run.</summary>
public sealed record ChildRunResult(
    Guid? RunId, AutomationRunStatus Status, IReadOnlyDictionary<string, JsonElement> Outputs, string? Refusal = null);

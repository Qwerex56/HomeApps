using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.20: the settings of an <c>output</c> node: what a manual run answers, name by name.</summary>
public sealed record OutputConfig(IReadOnlyDictionary<string, JsonElement> Values);

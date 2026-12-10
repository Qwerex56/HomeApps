using System.Text.Json;

namespace HomeMix.Api.Mcp;

/// <summary>What a tool answers: text for a person, and the data itself when the tool describes its <c>output</c>.</summary>
internal sealed record ToolAnswer(string Text, JsonElement? Structured = null);

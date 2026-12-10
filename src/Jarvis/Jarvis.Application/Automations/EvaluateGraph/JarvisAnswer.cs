using System.Text.Json.Nodes;

namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>What an "Ask Jarvis" block did.</summary>
/// <param name="Data"><c>text</c> and, with a schema, <c>json</c>; <c>null</c> on an error.</param>
/// <param name="DailyLimit">The error is the day's limit, which never switches an automation off (2.18).</param>
internal sealed record JarvisAnswer(JsonObject? Data, string? Summary, string? Error, bool DailyLimit = false);

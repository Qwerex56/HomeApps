using System.Text.Json.Nodes;

namespace Jarvis.Domain.Automations;

/// <summary>What the expressions of one run read: <c>trigger</c>, <c>input</c>, <c>nodes</c>, <c>now</c>, <c>household</c> and <c>me</c>.</summary>
public sealed record ExpressionScope(JsonObject Data, TimeZoneInfo Zone, DateTimeOffset Now);

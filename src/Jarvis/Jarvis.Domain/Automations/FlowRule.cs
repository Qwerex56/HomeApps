using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <param name="Cmp"><c>lt</c>, <c>lte</c>, <c>gt</c>, <c>gte</c>, <c>eq</c>, <c>neq</c>, <c>contains</c>, <c>notContains</c>, <c>startsWith</c>, <c>isEmpty</c> or <c>inList</c>.</param>
public sealed record FlowRule(string Field, string Cmp, JsonElement Value);

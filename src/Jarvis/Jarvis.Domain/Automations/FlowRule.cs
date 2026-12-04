using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <param name="Cmp"><c>lt</c>, <c>lte</c>, <c>gt</c>, <c>gte</c>, <c>eq</c>, <c>neq</c> or <c>contains</c>.</param>
public sealed record FlowRule(string Field, string Cmp, JsonElement Value);

using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>One step of an expression's pipe: a function of the white list with its literal arguments.</summary>
public sealed record ExpressionFunction(string Name, IReadOnlyList<JsonElement> Arguments);

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.21, 2.22: the inside of <c>{{ path | fn arg }}</c>.</summary>
/// <param name="Path">The names and list indexes (<see cref="int"/>) of the value.</param>
/// <param name="Text">The path as written, to name it when it is missing.</param>
public sealed record Expression(IReadOnlyList<object> Path, string Text, IReadOnlyList<ExpressionFunction> Functions);

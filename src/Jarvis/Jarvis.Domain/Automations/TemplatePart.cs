namespace Jarvis.Domain.Automations;

/// <summary>A piece of a text field: either plain <paramref name="Text"/> or an <paramref name="Expression"/>.</summary>
public sealed record TemplatePart(string? Text, Expression? Expression = null);

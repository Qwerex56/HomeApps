namespace Jarvis.Domain.Automations;

/// <summary>Where the editor draws a node; also the order of siblings at run time (<c>Y</c>, then the id).</summary>
public sealed record GraphPosition(double X, double Y);

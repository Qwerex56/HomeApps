namespace Jarvis.Domain.Automations;

/// <summary>Hours of the day, <c>[From, To)</c> as <c>HH:mm</c>; a window that ends before it starts runs over midnight.</summary>
public sealed record FlowTimeWindow(string From, string To);

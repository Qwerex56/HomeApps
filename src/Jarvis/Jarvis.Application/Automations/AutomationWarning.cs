namespace Jarvis.Application.Automations;

/// <summary>
/// automations 2.28: a block names a field its source no longer describes. In a scene (<paramref name="Kind"/>):
/// <c>missing_automation</c>, or <c>parameter</c> when <paramref name="Field"/> no longer fits the called automation.
/// </summary>
public sealed record AutomationWarning(string NodeId, string Field, string Source, string? SourceVersion, string? Kind = null);

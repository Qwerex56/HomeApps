namespace Jarvis.Application.Automations;

/// <summary>automations 2.28: a block names a field its source no longer describes.</summary>
public sealed record AutomationWarning(string NodeId, string Field, string Source, string? SourceVersion);

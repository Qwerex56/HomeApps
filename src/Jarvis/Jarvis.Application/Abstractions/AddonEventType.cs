namespace Jarvis.Application.Abstractions;

/// <summary>An event type an installed add-on or a plugin may announce.</summary>
public sealed record AddonEventType(string Source, string SourceName, string TargetKind, string Type, string Title, IReadOnlyList<EventField> Fields,
    string? SourceVersion = null);

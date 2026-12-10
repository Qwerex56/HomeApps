namespace Jarvis.Application.Abstractions;

/// <summary>An event whose data the source describes now.</summary>
public sealed record KnownTrigger(
    string Source, string EventType, Guid? DeviceId, string SourceName, string? SourceVersion, IReadOnlyList<EventField> Fields);

using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Automations;

/// <summary>One thing an automation may wait for.</summary>
public sealed record CatalogTrigger(
    string Scope, string Source, string SourceName, string EventType, string Title, Guid? DeviceId, IReadOnlyList<EventField> Fields,
    string? SourceVersion = null);

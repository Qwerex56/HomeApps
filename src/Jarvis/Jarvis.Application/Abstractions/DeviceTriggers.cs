namespace Jarvis.Application.Abstractions;

/// <summary>What a household device may trigger on: the values it reports and the events it sends.</summary>
public sealed record DeviceTriggers(Guid DeviceId, string Name, IReadOnlyList<EventField> Fields, IReadOnlyList<string> Events, string? SourceVersion = null);

namespace Jarvis.Application.Abstractions;

/// <param name="Type"><c>string</c>, <c>integer</c>, <c>number</c>, <c>boolean</c>, <c>object</c> or <c>array</c>.</param>
/// <param name="Fields">The fields of an object, or of an array's objects; at most 3 levels in all.</param>
/// <param name="ItemType">What an array holds.</param>
public sealed record EventField(string Name, string Title, string Type, IReadOnlyList<EventField>? Fields = null, string? ItemType = null);

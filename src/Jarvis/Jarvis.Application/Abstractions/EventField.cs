namespace Jarvis.Application.Abstractions;

/// <param name="Type"><c>string</c>, <c>integer</c>, <c>number</c> or <c>boolean</c>.</param>
public sealed record EventField(string Name, string Title, string Type);

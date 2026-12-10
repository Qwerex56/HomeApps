namespace HomeMix.Domain.Manifests;

/// <summary>
/// One field of an announced event's data or of a tool's output: <c>string</c>, <c>integer</c>, <c>number</c>,
/// <c>boolean</c>, <c>object</c> with <paramref name="Properties"/> or <c>array</c> of <paramref name="Items"/>.
/// </summary>
public sealed record AddonEventField(
    string Type, string? Description, IReadOnlyDictionary<string, AddonEventField>? Properties = null, AddonEventField? Items = null);

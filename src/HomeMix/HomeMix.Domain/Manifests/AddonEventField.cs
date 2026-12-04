namespace HomeMix.Domain.Manifests;

/// <summary>One field of an announced event's data: <c>string</c>, <c>integer</c>, <c>number</c> or <c>boolean</c>.</summary>
public sealed record AddonEventField(string Type, string? Description);

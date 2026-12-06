namespace HomeMix.Domain.Manifests;

/// <summary>A type of event the add-on announces, with a description of its data.</summary>
public sealed record AddonEvent(string Type, LocalizedText Title, IReadOnlyDictionary<string, AddonEventField> Data);

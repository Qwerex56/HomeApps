namespace Jarvis.Api.Tests;

/// <summary>Stands for a plugin's own contract, which JARVIS does not reference.</summary>
public sealed record PluginNoteAdded(Guid HouseholdId, string Title);

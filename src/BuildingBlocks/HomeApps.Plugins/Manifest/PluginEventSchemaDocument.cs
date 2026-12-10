namespace HomeApps.Plugins.Manifest;

/// <param name="Type">The full .NET type name, as in <c>publishes</c>.</param>
public sealed record PluginEventSchemaDocument(string Type, LocalizedText Title, IReadOnlyDictionary<string, PluginField> Data);

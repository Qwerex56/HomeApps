namespace HomeApps.Plugins.Manifest;

/// <summary>One field of a published message, as automations see it; at most <see cref="MaxDepth"/> levels.</summary>
/// <param name="Type"><c>string</c>, <c>integer</c>, <c>number</c>, <c>boolean</c>, <c>object</c> or <c>array</c>.</param>
/// <param name="Properties">The fields of an <c>object</c>.</param>
/// <param name="Items">What an <c>array</c> holds.</param>
public sealed record PluginField(
    string Type, LocalizedText? Title = null, IReadOnlyDictionary<string, PluginField>? Properties = null, PluginField? Items = null)
{
    public const int MaxDepth = 3;
}

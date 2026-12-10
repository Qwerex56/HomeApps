using System.Text.Json;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Automations;

/// <summary>Fields of described data (JSON Schema properties, add-on and plugin event data), at most <see cref="MaxDepth"/> levels.</summary>
public static class SchemaFields
{
    public const int MaxDepth = 3;
    private const int MaxFields = 50;

    /// <param name="properties">An object of field name to its schema.</param>
    public static IReadOnlyList<EventField> Of(JsonElement properties, int depth = 1) =>
        properties.ValueKind == JsonValueKind.Object
            ? [.. properties.EnumerateObject().Take(MaxFields).Select(p => Field(p.Name, null, p.Value, depth))]
            : [];

    public static EventField Field(string name, string? title, JsonElement schema, int depth = 1)
    {
        var type = Text(schema, "type") ?? "string";
        title ??= Title(schema) ?? name;
        switch (type)
        {
            case "object":
                return new EventField(name, title, type, Children(schema, depth));
            case "array":
                var items = schema.TryGetProperty("items", out var item) ? item : default;
                var itemType = Text(items, "type");
                return new EventField(name, title, type, itemType == "object" ? Children(items, depth) : null, itemType);
            default:
                return new EventField(name, title, type);
        }
    }

    private static IReadOnlyList<EventField>? Children(JsonElement schema, int depth) =>
        depth < MaxDepth && schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties)
            ? Of(properties, depth + 1)
            : null;

    private static string? Title(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (schema.TryGetProperty("title", out var title))
        {
            // A plugin's title is localized: Polish first.
            return title.ValueKind == JsonValueKind.String ? title.GetString() : Text(title, "pl") ?? Text(title, "en");
        }

        return Text(schema, "description");
    }

    private static string? Text(JsonElement owner, string property) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

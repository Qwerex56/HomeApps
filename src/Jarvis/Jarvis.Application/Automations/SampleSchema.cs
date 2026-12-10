using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Application.Automations;

/// <summary>automations 2.27: the shape of one answer as a JSON Schema. Names and types only, never a value.</summary>
public static class SampleSchema
{
    private const int MaxProperties = 50;

    public static JsonElement Of(JsonElement value) => JsonSerializer.SerializeToElement(Node(value, 0));

    private static JsonObject Node(JsonElement value, int depth)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var node = new JsonObject { ["type"] = "object" };
                if (depth <= SchemaFields.MaxDepth - 1)
                {
                    var properties = new JsonObject();
                    foreach (var property in value.EnumerateObject().Take(MaxProperties))
                    {
                        properties[property.Name] = Node(property.Value, depth + 1);
                    }

                    node["properties"] = properties;
                }

                return node;
            case JsonValueKind.Array:
                var array = new JsonObject { ["type"] = "array" };
                if (value.GetArrayLength() > 0)
                {
                    // An array is not a level of its own: its objects' fields are one below the array's name.
                    array["items"] = Node(value[0], depth);
                }

                return array;
            default:
                return new JsonObject
                {
                    ["type"] = value.ValueKind switch
                    {
                        JsonValueKind.Number => value.TryGetInt64(out _) ? "integer" : "number",
                        JsonValueKind.True or JsonValueKind.False => "boolean",
                        _ => "string",
                    },
                };
        }
    }
}

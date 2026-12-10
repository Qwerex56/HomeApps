using System.Text.Json;
using System.Text.Json.Nodes;
using HomeMix.Application.Data;
using HomeMix.Domain.Manifests;
using HomeMix.Domain.Tools;

namespace HomeMix.Api.Mcp;

/// <summary>
/// The <c>outputSchema</c> and structured content of a tool with a declared <c>output</c>: a script's returned object;
/// else an entry (its <c>key</c> and fields), and for <c>list</c> the entries under <c>items</c>.
/// </summary>
internal static class ToolOutput
{
    public static JsonElement? SchemaOf(AddonTool tool)
    {
        if (tool.Output is not { } output)
        {
            return null;
        }

        var properties = Properties(output);
        if (tool.Action != ToolAction.Script)
        {
            properties["key"] = new JsonObject { ["type"] = "string" };
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (tool.Action == ToolAction.List)
        {
            schema = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["items"] = new JsonObject { ["type"] = "array", ["items"] = schema } },
            };
        }

        return JsonSerializer.SerializeToElement(schema);
    }

    public static JsonElement Entry(DocumentView document) => JsonSerializer.SerializeToElement(Of(document));

    public static JsonElement Entries(IEnumerable<DocumentView> documents) =>
        JsonSerializer.SerializeToElement(new JsonObject { ["items"] = new JsonArray([.. documents.Select(d => (JsonNode)Of(d))]) });

    public static JsonElement? Returned(string answer)
    {
        try
        {
            var value = JsonElement.Parse(answer);
            return value.ValueKind == JsonValueKind.Object ? value : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonObject Of(DocumentView document)
    {
        var entry = document.Value.ValueKind == JsonValueKind.Object ? JsonObject.Create(document.Value)! : new JsonObject();
        entry["key"] = document.Key;
        return entry;
    }

    private static JsonObject Properties(IReadOnlyDictionary<string, AddonEventField> fields) =>
        new(fields.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)Property(f.Value))));

    private static JsonObject Property(AddonEventField field)
    {
        var property = new JsonObject { ["type"] = field.Type };
        if (field.Description is not null)
        {
            property["description"] = field.Description;
        }

        if (field.Properties is not null)
        {
            property["properties"] = Properties(field.Properties);
        }

        if (field.Items is not null)
        {
            property["items"] = Property(field.Items);
        }

        return property;
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace HomeMix.Domain.Manifests;

/// <summary>Reads a description of data (<c>events.publishes[].data</c>, <c>tools[].output</c>): fields up to <see cref="MaxDepth"/> levels.</summary>
internal static partial class DataFieldsReader
{
    public const int MaxDepth = 3;

    [GeneratedRegex("^[a-z][A-Za-z0-9_]{0,39}$")]
    private static partial Regex FieldPattern();

    public static Dictionary<string, AddonEventField> Read(JsonElement data, string at, List<string> problems, int depth = 1)
    {
        var fields = new Dictionary<string, AddonEventField>(StringComparer.Ordinal);
        if (data.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"{at} must be an object of fields.");
            return fields;
        }

        foreach (var field in data.EnumerateObject())
        {
            if (!FieldPattern().IsMatch(field.Name))
            {
                problems.Add($"{at}.{field.Name} needs a type: string, integer, number, boolean, object or array.");
            }
            else if (Field(field.Value, $"{at}.{field.Name}", problems, depth) is { } read)
            {
                fields[field.Name] = read;
            }
        }

        return fields;
    }

    private static AddonEventField? Field(JsonElement spec, string at, List<string> problems, int depth)
    {
        var type = Text(spec, "type");
        var description = Text(spec, "description");
        switch (type)
        {
            case "string" or "integer" or "number" or "boolean":
                return new AddonEventField(type, description);
            case "object" when spec.TryGetProperty("properties", out var properties):
                if (depth >= MaxDepth)
                {
                    problems.Add($"{at}: data goes at most {MaxDepth} levels deep.");
                    return null;
                }

                return new AddonEventField(type, description, Properties: Read(properties, at, problems, depth + 1));
            case "object":
                return new AddonEventField(type, description);
            case "array":
                var items = spec.TryGetProperty("items", out var item) ? Field(item, $"{at}.items", problems, depth) : null;
                return new AddonEventField(type, description, Items: items);
            default:
                problems.Add($"{at} needs a type: string, integer, number, boolean, object or array.");
                return null;
        }
    }

    private static string? Text(JsonElement owner, string property) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace HomeMix.Domain.Manifests;

/// <summary>Reads <c>homemix.json</c> <c>events</c> for <see cref="ManifestReader"/>, adding every problem it finds to the shared list.</summary>
internal sealed partial class EventsReader(JsonElement root, List<string> problems)
{
    private static readonly HashSet<string> FieldTypes = new(StringComparer.Ordinal) { "string", "integer", "number", "boolean" };

    [GeneratedRegex("^[a-z][a-z0-9_.]{0,63}$")]
    private static partial Regex TypePattern();

    [GeneratedRegex("^[a-z][a-z0-9-]{1,30}:[a-z][A-Za-z0-9_.]{0,127}$")]
    private static partial Regex ListenPattern();

    [GeneratedRegex("^[a-z][A-Za-z0-9_]{0,39}$")]
    private static partial Regex FieldPattern();

    public AddonEventsDeclaration? Events()
    {
        if (!root.TryGetProperty("events", out var element))
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            problems.Add("events must be an object.");
            return null;
        }

        var publishes = Items(element, "publishes", AddonEventsDeclaration.MaxPublishes)
            .Select((item, index) => Published(item, $"events.publishes[{index}]"))
            .OfType<AddonEvent>()
            .ToList();
        if (publishes.Select(e => e.Type).Distinct(StringComparer.Ordinal).Count() != publishes.Count)
        {
            problems.Add("events.publishes: every type must be different.");
        }

        var listens = new List<string>();
        foreach (var item in Items(element, "listens", AddonEventsDeclaration.MaxListens))
        {
            if (item.ValueKind == JsonValueKind.String && ListenPattern().IsMatch(item.GetString()!))
            {
                listens.Add(item.GetString()!);
            }
            else
            {
                problems.Add("events.listens: each must be \"source:type\", e.g. devices:device.event.button.");
            }
        }

        return new AddonEventsDeclaration(publishes, [.. listens.Distinct(StringComparer.Ordinal)]);
    }

    private List<JsonElement> Items(JsonElement events, string property, int max)
    {
        if (!events.TryGetProperty(property, out var value))
        {
            return [];
        }

        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > max)
        {
            problems.Add($"events.{property} must be an array of at most {max}.");
            return [];
        }

        return [.. value.EnumerateArray()];
    }

    private AddonEvent? Published(JsonElement item, string at)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"{at} must be an object.");
            return null;
        }

        var type = Text(item, "type");
        if (type is null || !TypePattern().IsMatch(type))
        {
            problems.Add($"{at}.type must be a name of lowercase letters, digits, '.' and '_'.");
            return null;
        }

        var title = item.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.Object ? t : default;
        var pl = title.ValueKind == JsonValueKind.Object ? Text(title, "pl") : null;
        if (string.IsNullOrWhiteSpace(pl) || pl.Length > 200 || Text(title, "en") is { Length: > 200 })
        {
            problems.Add($"{at}.title needs a Polish text (pl) of at most 200 characters, and optionally en.");
            return null;
        }

        var en = Text(title, "en");
        return new AddonEvent(type, new LocalizedText(pl, string.IsNullOrWhiteSpace(en) ? pl : en), Data(item, at));
    }

    private Dictionary<string, AddonEventField> Data(JsonElement item, string at)
    {
        var fields = new Dictionary<string, AddonEventField>(StringComparer.Ordinal);
        if (!item.TryGetProperty("data", out var data))
        {
            return fields;
        }

        if (data.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"{at}.data must be an object of fields.");
            return fields;
        }

        foreach (var field in data.EnumerateObject())
        {
            var type = field.Value.ValueKind == JsonValueKind.Object ? Text(field.Value, "type") : null;
            if (!FieldPattern().IsMatch(field.Name) || type is null || !FieldTypes.Contains(type))
            {
                problems.Add($"{at}.data.{field.Name} needs a type: string, integer, number or boolean.");
                continue;
            }

            fields[field.Name] = new AddonEventField(type, Text(field.Value, "description"));
        }

        return fields;
    }

    private static string? Text(JsonElement owner, string property) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

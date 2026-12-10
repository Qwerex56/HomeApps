using System.Text;
using System.Text.Json;
using Jarvis.Application.Automations;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events;

/// <summary>
/// household-events 2.7: a plugin's message, whose .NET type JARVIS does not have, as a bus event. The server picks the
/// scope by a fixed rule (ADR, event inventory): one that names a person (<c>userId</c>) is that account's alone, the
/// narrower audience even with a <c>householdId</c>; else it is its household's, for members. The plugin checked the
/// right to write it. A message naming neither, or a person it cannot read, is not recorded. Identifiers are kept as
/// data (2.1), and the fields the plugin's manifest describes (automations 2.26), at most 3 levels deep; the receiver
/// fetches anything else with its own rights.
/// </summary>
public static class PluginEventTranslation
{
    /// <summary>The core's contracts have their own consumer or none on purpose (notifications are private, JARVIS's RPC carries chat context).</summary>
    private const string CoreContracts = "HomeApps.Contracts.";

    /// <summary>MassTransit's exchange for a message type from a manifest (<c>Namespace.Type</c> to <c>Namespace:Type</c>), or <c>null</c> for one the bus leaves alone.</summary>
    public static string? ExchangeOf(string typeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        var dot = typeName.LastIndexOf('.');
        return dot <= 0 || dot == typeName.Length - 1 || typeName.Contains('+', StringComparison.Ordinal) || typeName.Contains('`', StringComparison.Ordinal)
            || typeName.StartsWith(CoreContracts, StringComparison.Ordinal)
            ? null
            : $"{typeName[..dot]}:{typeName[(dot + 1)..]}";
    }

    /// <summary>The bus type of a plugin's message: its class name in snake case.</summary>
    public static string TypeOf(string typeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        return Snake(typeName[(typeName.LastIndexOf('.') + 1)..]);
    }

    /// <summary>A plugin's message as people read it in the automations' catalog: <c>TaskCompleted</c> is "Task completed".</summary>
    public static string TitleOf(string typeName)
    {
        var words = TypeOf(typeName).Replace('_', ' ');
        return words.Length == 0 ? words : string.Concat(char.ToUpperInvariant(words[0]).ToString(), words[1..]);
    }

    /// <param name="schema">The described fields of this message (<c>events.schemas[].data</c> of the manifest), if any.</param>
    public static RecordBusEventCommand? From(
        string pluginId, string typeName, JsonElement message, DateTimeOffset at, JsonElement? schema = null)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        if (message.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var userId = Id(message, "userId");
        var householdId = Id(message, "householdId");

        // A person who is named but unreadable must not turn a private item into the whole household's.
        var unreadablePerson = userId is null && message.TryGetProperty("userId", out var person) && person.ValueKind != JsonValueKind.Null;
        if (unreadablePerson || (userId is null && householdId is null))
        {
            return null;
        }

        var name = typeName[(typeName.LastIndexOf('.') + 1)..];
        var account = userId is not null;
        return new RecordBusEventCommand(
            account ? EventScope.Account : EventScope.Household,
            account ? null : householdId,
            userId,
            pluginId,
            Snake(name),
            $"{pluginId}: {name}",
            account ? EventVisibility.OwnerOnly : EventVisibility.Member,
            at,
            Data(message, schema));
    }

    private static Guid? Id(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) && id != Guid.Empty
            ? id
            : null;

    /// <summary>The top-level fields that are GUIDs and the described ones; too much for the bus leaves the identifiers.</summary>
    private static string Data(JsonElement message, JsonElement? schema)
    {
        var identifiers = message.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.String && p.Value.TryGetGuid(out _))
            .ToDictionary(p => p.Name, p => (object?)p.Value.GetGuid());
        if (schema is not { ValueKind: JsonValueKind.Object } fields)
        {
            return JsonSerializer.Serialize(identifiers);
        }

        var data = new Dictionary<string, object?>(identifiers);
        foreach (var (name, value) in Described(message, fields, 1))
        {
            data[name] = value;
        }

        var json = JsonSerializer.Serialize(data);
        return json.Length <= BusEvent.MaxDataLength ? json : JsonSerializer.Serialize(identifiers);
    }

    private static Dictionary<string, object?> Described(JsonElement value, JsonElement fields, int depth)
    {
        var kept = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields.EnumerateObject())
        {
            if (value.TryGetProperty(field.Name, out var found) && Value(found, field.Value, depth) is { } read)
            {
                kept[field.Name] = read;
            }
        }

        return kept;
    }

    private static object? Value(JsonElement value, JsonElement spec, int depth)
    {
        var type = spec.ValueKind == JsonValueKind.Object && spec.TryGetProperty("type", out var t) ? t.ToString() : null;
        switch (type)
        {
            case "object" when value.ValueKind == JsonValueKind.Object:
                return depth < SchemaFields.MaxDepth && spec.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object
                    ? Described(value, properties, depth + 1)
                    : null;
            case "array" when value.ValueKind == JsonValueKind.Array && spec.TryGetProperty("items", out var items):
                return value.EnumerateArray().Select(item => Value(item, items, depth)).Where(item => item is not null).ToList();
            case "string" when value.ValueKind == JsonValueKind.String:
            case "integer" or "number" when value.ValueKind == JsonValueKind.Number:
            case "boolean" when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                return value.Clone();
            default:
                return null;
        }
    }

    private static string Snake(string name)
    {
        var snake = new StringBuilder();
        foreach (var c in name)
        {
            if (char.IsUpper(c) && snake.Length > 0)
            {
                snake.Append('_');
            }

            snake.Append(char.ToLowerInvariant(c));
        }

        return snake.ToString();
    }
}

using System.Text;
using System.Text.Json;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events;

/// <summary>
/// household-events 2.7: a plugin's message, whose .NET type JARVIS does not have, as a bus event. The server picks the
/// scope by a fixed rule (ADR, event inventory): one that names a person (<c>userId</c>) is that account's alone, the
/// narrower audience even with a <c>householdId</c>; else it is its household's, for members. The plugin checked the
/// right to write it. A message naming neither, or a person it cannot read, is not recorded. Only identifiers are kept
/// as data (2.1): the receiver fetches the details with its own rights.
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

    public static RecordBusEventCommand? From(string pluginId, string typeName, JsonElement message, DateTimeOffset at)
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
            Identifiers(message));
    }

    private static Guid? Id(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) && id != Guid.Empty
            ? id
            : null;

    /// <summary>The top-level fields that are GUIDs; text, numbers and nested values never reach the bus.</summary>
    private static string Identifiers(JsonElement message) =>
        JsonSerializer.Serialize(message.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.String && p.Value.TryGetGuid(out _))
            .ToDictionary(p => p.Name, p => p.Value.GetGuid()));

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

using System.Text;
using System.Text.Json;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events;

/// <summary>
/// household-events 2.7: a plugin's message, whose .NET type JARVIS does not have, as a bus event. One that names a
/// person (<c>userId</c>) is that account's alone; else it is its household's (<c>householdId</c>), for members. The
/// plugin checked the right to write it. A message naming neither is not recorded.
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

    public static RecordBusEventCommand? From(string pluginId, string typeName, JsonElement message, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        if (message.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var userId = Id(message, "userId");
        var householdId = Id(message, "householdId");
        if (userId is null && householdId is null)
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
            message.GetRawText());
    }

    private static Guid? Id(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) && id != Guid.Empty
            ? id
            : null;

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

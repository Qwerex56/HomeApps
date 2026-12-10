using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jarvis.Domain.Automations;

/// <summary>household-events 2.19, 2.21: the rules of a flow, without anything that talks to the outside.</summary>
public static class FlowDefinition
{
    public const int MaxActions = 10;
    public const int MaxRules = 10;
    public const int MaxJsonLength = 8192;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly string[] Edges = ["any", "changed", "roseTo", "fellTo"];
    private static readonly string[] Comparisons = ["lt", "lte", "gt", "gte", "eq", "neq", "contains"];

    /// <summary>Whether the flow is well formed; what it may touch is checked separately.</summary>
    public static bool IsValid(FlowTrigger? trigger, FlowCondition? condition, FlowActions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        if (!IsValidTrigger(trigger) || (condition is not null && !IsValidCondition(condition)))
        {
            return false;
        }

        return actions.Then.Count is > 0 and <= MaxActions && actions.Else.Count <= MaxActions
            && (actions.Else.Count == 0 || condition is not null)
            && actions.All.All(IsValidAction)
            && Fits(actions);
    }

    public static bool IsValidTrigger(FlowTrigger? trigger) =>
        trigger is not null && !string.IsNullOrWhiteSpace(trigger.Source) && !string.IsNullOrWhiteSpace(trigger.EventType)
        && !(trigger.Edge is { } edge && (!Edges.Contains(edge) || (edge != "any" && string.IsNullOrWhiteSpace(trigger.Field))))
        && !(trigger.TimeWindow is { } window && (!TryTime(window.From, out _) || !TryTime(window.To, out _)))
        && Fits(trigger);

    public static bool IsValidCondition(FlowCondition? condition) =>
        condition is not null && condition.Op is "and" or "or" && condition.Rules is { Count: > 0 and <= MaxRules }
        && !condition.Rules.Any(r => r is null || string.IsNullOrWhiteSpace(r.Field) || !Comparisons.Contains(r.Cmp)
            || r.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Array)
        && Fits(condition);

    private static bool Fits<T>(T part) => JsonSerializer.Serialize(part, Json).Length <= MaxJsonLength;

    public static bool IsValidAction(FlowAction? action) => action is not null && Fits(action) && action.Kind switch
    {
        FlowAction.McpTool => !string.IsNullOrWhiteSpace(action.Tool)
            && action.Args is null or { ValueKind: JsonValueKind.Object or JsonValueKind.Null }
            && !action.HasUnclearHousehold(),
        FlowAction.Notification => action.Notify is { UserIds.Count: > 0, Title.Length: > 0 and <= 100, Body.Length: <= 500 },
        FlowAction.WebhookCall => action.Webhook is { Url.Length: > 0 and <= 512 },
        _ => false,
    };

    /// <summary>
    /// household-events 2.26: every action concerns only <paramref name="userId"/>: a notification to them alone, a tool of
    /// their account's add-on, or their own webhook.
    /// </summary>
    public static bool IsSelfOnly(FlowActions actions, Guid userId, Func<string, bool> isAddonTool)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(isAddonTool);
        return actions.All.All(a => a.Kind switch
        {
            FlowAction.Notification => a.Notify is { } n && n.UserIds.Count == 1 && n.UserIds[0] == userId,
            FlowAction.McpTool => IsOwnAccountTool(a, isAddonTool),
            _ => true,
        });
    }

    public static bool IsOwnAccountTool(FlowAction action, Func<string, bool> isAddonTool)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(isAddonTool);
        return action.Kind == FlowAction.McpTool && action.Tool is { } tool && isAddonTool(tool)
            && string.Equals(action.ArgumentHousehold(), FlowAction.MyAccount, StringComparison.Ordinal);
    }

    /// <summary>What was confirmed when saving (2.24): any change of the actions gives another value.</summary>
    public static string Hash(string actionsJson) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(actionsJson)));

    /// <summary>
    /// 2.21: whether the event is the change the trigger waits for, and the value to compare the next one with. A device
    /// reports only values that differ from the stored ones, so without a previous value a boolean it reports has just
    /// changed (<paramref name="reportsChangesOnly"/>).
    /// </summary>
    public static (bool Fires, string? State) Edge(FlowTrigger trigger, JsonElement? data, string? lastState, bool reportsChangesOnly)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        if (string.IsNullOrWhiteSpace(trigger.Field))
        {
            return (true, lastState);
        }

        if (Value(data, trigger.Field) is not { } now)
        {
            return (false, lastState);
        }

        var state = now.GetRawText();
        JsonElement? before = lastState is null ? null : JsonElement.Parse(lastState);
        var fires = trigger.Edge switch
        {
            "changed" => before is { } b ? !Same(b, now) : reportsChangesOnly,
            "roseTo" => Rank(now) is { } n && (before is { } b ? Rank(b) is { } p && n > p : reportsChangesOnly && now.ValueKind == JsonValueKind.True),
            "fellTo" => Rank(now) is { } n && (before is { } b ? Rank(b) is { } p && n < p : reportsChangesOnly && now.ValueKind == JsonValueKind.False),
            _ => true,
        };
        return (fires, state);
    }

    public static bool InWindow(FlowTimeWindow? window, DateTimeOffset at, TimeZoneInfo zone)
    {
        if (window is null || !TryTime(window.From, out var from) || !TryTime(window.To, out var to))
        {
            return true;
        }

        var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        return from <= to ? local >= from && local < to : local >= from || local < to;
    }

    public static bool Holds(FlowCondition? condition, JsonElement? data)
    {
        if (condition is null)
        {
            return true;
        }

        return condition.Op == "or" ? condition.Rules.Any(r => Holds(r, data)) : condition.Rules.All(r => Holds(r, data));
    }

    /// <summary>
    /// Why a condition that does not hold says "no" for a reason other than the value: a field the event does not carry, or a
    /// number compared with something that is not one (2.13). <c>null</c> when it is a plain "no".
    /// </summary>
    public static string? Mismatch(FlowCondition? condition, JsonElement? data)
    {
        if (condition is null)
        {
            return null;
        }

        var reasons = new List<string>();
        foreach (var rule in condition.Rules)
        {
            if (Value(data, rule.Field) is not { } value)
            {
                reasons.Add($"brak pola {rule.Field}");
            }
            else if (rule.Cmp is "lt" or "lte" or "gt" or "gte" && (Number(value) is null || Number(rule.Value) is null))
            {
                reasons.Add($"pole {rule.Field} lub wartość nie jest liczbą");
            }
        }

        return reasons.Count == 0 ? null : string.Join("; ", reasons);
    }

    /// <summary>Whether a number is compared with something that is not one; a field that is merely absent is not that.</summary>
    public static bool HasTypeMismatch(FlowCondition? condition, JsonElement? data) =>
        condition is not null && condition.Rules.Any(r =>
            r.Cmp is "lt" or "lte" or "gt" or "gte" && Value(data, r.Field) is { } value && (Number(value) is null || Number(r.Value) is null));

    private static bool Holds(FlowRule rule, JsonElement? data)
    {
        if (Value(data, rule.Field) is not { } value)
        {
            return false;
        }

        if (rule.Cmp == "eq")
        {
            return Same(value, rule.Value);
        }

        if (rule.Cmp == "neq")
        {
            return !Same(value, rule.Value);
        }

        if (rule.Cmp == "contains")
        {
            return value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray().Any(item => Same(item, rule.Value))
                : Text(value).Contains(Text(rule.Value), StringComparison.OrdinalIgnoreCase);
        }

        if (Number(value) is not { } left || Number(rule.Value) is not { } right)
        {
            return false;
        }

        return rule.Cmp switch
        {
            "lt" => left < right,
            "lte" => left <= right,
            "gt" => left > right,
            "gte" => left >= right,
            _ => false,
        };
    }

    /// <summary>A field of the event's data; a dot is first part of the name (devices namespace their values) and only then a path.</summary>
    private static JsonElement? Value(JsonElement? data, string field)
    {
        if (data is not { ValueKind: JsonValueKind.Object } current)
        {
            return null;
        }

        if (current.TryGetProperty(field, out var direct))
        {
            return direct;
        }

        foreach (var part in field.Split('.'))
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(part, out current))
            {
                return null;
            }
        }

        return current;
    }

    private static bool Same(JsonElement left, JsonElement right) =>
        Number(left) is { } a && Number(right) is { } b ? a == b : string.Equals(Text(left), Text(right), StringComparison.OrdinalIgnoreCase);

    private static string Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    private static double? Number(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) => n,
        _ => null,
    };

    private static double? Rank(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => 1,
        JsonValueKind.False => 0,
        _ => Number(value),
    };

    private static bool TryTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}

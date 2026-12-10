using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <param name="Kind"><c>mcp_tool</c>, <c>notify</c>, <c>webhook</c> or <c>ask_jarvis</c>.</param>
/// <param name="Tool">The tool's name at the gateway, for <c>mcp_tool</c>.</param>
public sealed record FlowAction(
    string Kind,
    string? Tool = null,
    JsonElement? Args = null,
    FlowNotify? Notify = null,
    FlowWebhook? Webhook = null,
    FlowJarvis? Jarvis = null)
{
    public const string McpTool = "mcp_tool";
    public const string Notification = "notify";
    public const string WebhookCall = "webhook";
    public const string AskJarvis = "ask_jarvis";

    /// <summary>How a person's own account is named in an add-on tool's <c>household</c> argument.</summary>
    public const string MyAccount = "my account";

    /// <summary>
    /// Whether an argument names a household, however it is spelled: <c>household</c>, <c>householdId</c>, in any case,
    /// with or without <c>_</c> or <c>-</c>.
    /// </summary>
    public static bool IsHouseholdKey(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var plain = name.Replace("_", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        return plain.Equals("household", StringComparison.OrdinalIgnoreCase) || plain.Equals("householdId", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The arguments name a household more than once, or not as text: what the tool would take cannot be told.</summary>
    public bool HasUnclearHousehold()
    {
        var named = HouseholdArguments();
        return named.Count > 1 || named.Any(p => p.Value.ValueKind != JsonValueKind.String);
    }

    /// <summary>The household the arguments name, or <c>null</c> when they name none (or not clearly).</summary>
    public string? ArgumentHousehold() => HasUnclearHousehold() ? null : HouseholdArguments().Select(p => p.Value.GetString()).FirstOrDefault();

    private List<JsonProperty> HouseholdArguments() =>
        Args is { ValueKind: JsonValueKind.Object } args ? [.. args.EnumerateObject().Where(p => IsHouseholdKey(p.Name))] : [];
}

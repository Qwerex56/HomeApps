using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <param name="Kind"><c>mcp_tool</c>, <c>notify</c> or <c>webhook</c>.</param>
/// <param name="Tool">The tool's name at the gateway, for <c>mcp_tool</c>.</param>
public sealed record FlowAction(
    string Kind,
    string? Tool = null,
    JsonElement? Args = null,
    FlowNotify? Notify = null,
    FlowWebhook? Webhook = null)
{
    public const string McpTool = "mcp_tool";
    public const string Notification = "notify";
    public const string WebhookCall = "webhook";

    /// <summary>How a person's own account is named in an add-on tool's <c>household</c> argument.</summary>
    public const string MyAccount = "my account";

    /// <summary>The household the arguments name (<c>household</c> or <c>householdId</c>), or <c>null</c>.</summary>
    public string? ArgumentHousehold()
    {
        if (Args is not { ValueKind: JsonValueKind.Object } args)
        {
            return null;
        }

        foreach (var name in (string[])["household", "householdId"])
        {
            if (args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }
}

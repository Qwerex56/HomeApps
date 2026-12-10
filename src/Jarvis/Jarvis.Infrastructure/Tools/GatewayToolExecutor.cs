using System.Text.Json.Nodes;
using System.Text.Json;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Infrastructure.Gateway;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Jarvis.Infrastructure.Tools;

/// <summary>A confirmed action, called on the source that owns the tool with a fresh delegated token of the person.</summary>
public sealed class GatewayToolExecutor(IToolSources sources, SourceConnector connector, IDelegation delegation) : IToolExecutor, IAutomationTools
{
    public Task<ToolOutcome> CallAsync(Guid userId, string tool, string? arguments, CancellationToken cancellationToken) =>
        CallAsync(userId, tool, arguments, "confirmation", cancellationToken);

    public async Task<ToolSource?> SourceOfAsync(string tool, CancellationToken cancellationToken) =>
        (await sources.ListAsync(cancellationToken)).FirstOrDefault(s => s.Own(tool) is not null);

    public async Task<IReadOnlyList<AutomationTool>> ListAsync(Guid userId, string reference, CancellationToken cancellationToken)
    {
        var all = await sources.ListAsync(cancellationToken);
        var token = await delegation.TokenForAsync(userId, "app", reference, cancellationToken);
        var perSource = await Task.WhenAll(all.Select(source => ToolsOfAsync(source, token, cancellationToken)));
        return [.. perSource.SelectMany(list => list).DistinctBy(t => t.Name)];
    }

    private async Task<IReadOnlyList<AutomationTool>> ToolsOfAsync(ToolSource source, string token, CancellationToken cancellationToken)
    {
        try
        {
            await using var client = await connector.ConnectAsync(source, token, cancellationToken);
            var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);
            return [.. tools.Select(t => t.ProtocolTool).Select(t =>
            {
                var readOnly = t.Annotations?.ReadOnlyHint == true;
                return new AutomationTool(
                    source.Expose(t.Name), t.Title ?? t.Annotations?.Title ?? t.Name, t.Description, t.InputSchema, readOnly,
                    !readOnly && t.Annotations?.DestructiveHint != false, source.Name, source.Kind, HouseholdOf(source, t),
                    source.Kind == ToolSourceKind.Devices && t.Meta?["homeapps/purpose"] is JsonValue p && p.TryGetValue<string>(out var purpose)
                        && purpose == "computer",
                    t.OutputSchema,
                    t.Meta?["homeapps/sourceVersion"] is JsonValue s && s.TryGetValue<string>(out var version) ? version : client.ServerInfo?.Version);
            })];
        }
        catch (Exception exception) when (exception is McpException or HttpRequestException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // A source that does not answer leaves out only its own tools.
            return [];
        }
    }

    /// <summary>Only Devices says which household a tool belongs to.</summary>
    private static Guid? HouseholdOf(ToolSource source, Tool tool) =>
        source.Kind == ToolSourceKind.Devices && tool.Meta?["homeapps/household"] is JsonValue v && v.TryGetValue<string>(out var s)
            && Guid.TryParse(s, out var id) ? id : null;

    public async Task<ToolOutcome> CallAsync(Guid userId, string tool, string? arguments, string reference, CancellationToken cancellationToken)
    {
        foreach (var source in await sources.ListAsync(cancellationToken))
        {
            if (source.Own(tool) is not { } own)
            {
                continue;
            }

            var token = await delegation.TokenForAsync(userId, "app", reference, cancellationToken);
            try
            {
                await using var client = await connector.ConnectAsync(source, token, cancellationToken);
                var result = await client.CallToolAsync(new CallToolRequestParams
                {
                    Name = own,
                    Arguments = string.IsNullOrWhiteSpace(arguments) ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments),
                }, cancellationToken);
                return new ToolOutcome(TextOf(result), result.IsError == true, result.StructuredContent);
            }
            catch (Exception exception) when (exception is McpException or HttpRequestException)
            {
                return new ToolOutcome($"{source.Name} did not answer; try again in a moment.", true);
            }
        }

        return new ToolOutcome($"There is no tool named {tool}.", true);
    }

    public static string TextOf(CallToolResult result) =>
        string.Join(Environment.NewLine, result.Content.OfType<TextContentBlock>().Select(t => t.Text));
}

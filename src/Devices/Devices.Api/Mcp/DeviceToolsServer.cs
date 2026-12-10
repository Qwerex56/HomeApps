using System.Text.Json;
using System.Text.Json.Nodes;
using Devices.Application.Common;
using Devices.Application.Tools.CallTool;
using Devices.Application.Tools.ListTools;
using HomeApps.BuildingBlocks.Mcp;
using MediatR;
using ModelContextProtocol.Protocol;

namespace Devices.Api.Mcp;

/// <summary>
/// The MCP tools of Devices are not fixed: they are the actions of the caller's devices connected right now, listed and
/// called by name. An action that wants a "tak" is marked destructive, so JARVIS's gateway asks for it first (S6).
/// </summary>
internal sealed class DeviceToolsServer(ISender sender)
{
    /// <summary>The <c>_meta</c> key naming the household of a household device's tool; JARVIS's gateway caps it by that household (H-2).</summary>
    public const string HouseholdMeta = "homeapps/household";

    /// <summary>The <c>_meta</c> key of a tool on a person's own computer (value <c>computer</c>); JARVIS's gateway keeps it away from household satellites (R1).</summary>
    public const string PurposeMeta = "homeapps/purpose";

    /// <summary>The <c>_meta</c> key with the version of what describes a tool's data; a sample JARVIS took holds for it only.</summary>
    public const string SourceVersionMeta = "homeapps/sourceVersion";

    private static readonly JsonElement NoInput = JsonElement.Parse("""{"type":"object","properties":{}}""");

    public async ValueTask<ListToolsResult> ListToolsAsync(CancellationToken cancellationToken)
    {
        var tools = await sender.Send(new ListToolsQuery(), cancellationToken);
        return new ListToolsResult
        {
            Tools = tools.IsFailed ? [] : [.. tools.Value.Select(t => new Tool
            {
                Name = t.Name,
                Description = t.Description,
                InputSchema = t.InputSchema is null ? NoInput : JsonElement.Parse(t.InputSchema),
                OutputSchema = t.OutputSchema is null ? null : JsonElement.Parse(t.OutputSchema),
                Annotations = new ToolAnnotations
                {
                    ReadOnlyHint = t.ReadOnly,
                    DestructiveHint = t.NeedsConfirmation,
                    OpenWorldHint = false,
                },
                Meta = MetaOf(t),
            })],
        };
    }

    private static JsonObject? MetaOf(DeviceTool tool)
    {
        if (tool.HouseholdId is null && !tool.OnComputer && tool.SourceVersion is null)
        {
            return null;
        }

        var meta = new JsonObject();
        if (tool.HouseholdId is { } household)
        {
            meta[HouseholdMeta] = household.ToString();
        }

        if (tool.OnComputer)
        {
            meta[PurposeMeta] = "computer";
        }

        if (tool.SourceVersion is not null)
        {
            meta[SourceVersionMeta] = tool.SourceVersion;
        }

        return meta;
    }

    public async ValueTask<CallToolResult> CallToolAsync(CallToolRequestParams request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        JsonElement? input = request.Arguments is { Count: > 0 } arguments ? JsonSerializer.SerializeToElement(arguments) : null;
        var result = await sender.Send(new CallToolCommand(request.Name, input), cancellationToken);
        return result.IsSuccess && Described(request.Name) && StructuredOf(result.Value) is { } structured
            ? ToolResult.Structured(result.Value, structured)
            : ToolResult.From(result, text => string.IsNullOrWhiteSpace(text) ? "Done." : text);
    }

    /// <summary>The generated read tools, which answer in JSON and declare its shape.</summary>
    private static bool Described(string name) =>
        name == "devices_describe" || name.EndsWith("_state", StringComparison.Ordinal) || name.EndsWith("_events", StringComparison.Ordinal);

    /// <summary>Structured content is an object: a list goes in as <c>items</c>.</summary>
    private static JsonElement? StructuredOf(string text)
    {
        try
        {
            var value = JsonElement.Parse(text);
            return value.ValueKind switch
            {
                JsonValueKind.Object => value,
                JsonValueKind.Array => JsonSerializer.SerializeToElement(new { items = value }),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

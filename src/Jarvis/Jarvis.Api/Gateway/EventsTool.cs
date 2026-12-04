using System.Globalization;
using System.Text;
using System.Text.Json;
using HomeApps.BuildingBlocks.Api.Auth;
using HomeApps.BuildingBlocks.Mcp;
using Jarvis.Api.Endpoints;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.ListBusEvents;
using MediatR;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;

namespace Jarvis.Api.Gateway;

/// <summary>
/// <c>jarvis_events</c>: the event bus's history as the caller may read it, for an MCP client that cannot keep a stream
/// open. JARVIS's own run and the person's own token read with the person's rights; a connected app only with "Read
/// events" and only as far as its consent goes, exactly as <c>GET /jarvis/events</c>; a satellite only its household.
/// </summary>
internal sealed class EventsTool(Caller caller, ISender sender, IOptions<JwtOptions> jwt, IEventStreamRegistry streams)
{
    public const string Name = "jarvis_events";
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    private static readonly JsonElement Schema = JsonElement.Parse("""
        {"type":"object","properties":{
          "scope":{"type":"string","enum":["all","household","account"],"description":"Whose events: a household's, the person's account, or both (default)."},
          "householdId":{"type":"string","description":"The household's id (as my_households shows it), with scope household."},
          "since":{"type":"string","description":"The id of the last event already seen: only newer ones come back. Without it, the newest."},
          "limit":{"type":"integer","description":"How many, 1-50 (default 20)."}
        }}
        """);

    public static Tool Definition { get; } = new()
    {
        Name = Name,
        Title = "Recent events",
        Description = "What happened lately in the person's households and on their account (devices, members, plugins, add-ons): "
            + "time, source, type, a short summary and ids. Read details with the source's own tools.",
        InputSchema = Schema,
        Annotations = new ToolAnnotations { ReadOnlyHint = true, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false },
    };

    public async Task<CallToolResult> CallAsync(IDictionary<string, JsonElement>? arguments, CancellationToken cancellationToken)
    {
        var scope = Text(arguments, "scope");
        var householdId = Text(arguments, "householdId");
        var limit = arguments is not null && arguments.TryGetValue("limit", out var asked) && asked.TryGetInt32(out var n)
            ? Math.Clamp(n, 1, MaxLimit)
            : DefaultLimit;

        ExternalGrant? grant = null;
        if (!caller.Delegated && ConnectedAppCaller.From(caller.Principal, jwt.Value.Audience) is { } app)
        {
            if (!app.Read || streams.IsSessionRevoked(app.Grant.SessionId))
            {
                return ToolResult.Error("This app may not read events: connect it again and tick \"Read events\".");
            }

            grant = app.Grant;
        }

        if (streams.IsBlocked(caller.UserId))
        {
            return ToolResult.Error("This account cannot read events now.");
        }

        if (caller.HouseholdClaim is { } own)
        {
            (scope, householdId) = ("household", own.ToString());
        }

        var result = await sender.Send(new ListBusEventsQuery(caller.UserId, scope, householdId, Text(arguments, "since"), limit, grant), cancellationToken);
        return ToolResult.From(result, Describe);
    }

    private static string Describe(IReadOnlyList<BusEventView> events)
    {
        if (events.Count == 0)
        {
            return "No events.";
        }

        var text = new StringBuilder();
        foreach (var e in events)
        {
            text.Append(CultureInfo.InvariantCulture, $"- {e.Id} {e.OccurredAt:yyyy-MM-dd HH:mm:ss}Z {e.Source} {e.Type}");
            text.Append(e.HouseholdId is { } household ? $" household={household}" : " account");
            text.Append(CultureInfo.InvariantCulture, $": {e.Summary}");
            if (e.Data is { } data)
            {
                text.Append(' ').Append(data.GetRawText());
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    private static string? Text(IDictionary<string, JsonElement>? arguments, string name) =>
        arguments is not null && arguments.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

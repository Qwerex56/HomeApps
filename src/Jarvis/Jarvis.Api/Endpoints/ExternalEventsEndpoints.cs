using System.Security.Claims;
using FluentResults;
using HomeApps.BuildingBlocks.Api.Auth;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Application.Abstractions;
using Jarvis.Api.Requests;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.DeleteWebhook;
using Jarvis.Application.Events.ListBusEvents;
using Jarvis.Application.Events.ListWebhooks;
using Jarvis.Application.Events.RegisterWebhook;
using Jarvis.Domain.Events;
using MediatR;
using Microsoft.Extensions.Options;

namespace Jarvis.Api.Endpoints;

/// <summary>
/// household-events 2.13-2.17: the gateway for connected apps. Reading and webhooks only, each as far as the person
/// consented; the app's own sign-in uses <c>/jarvis/api</c> instead.
/// </summary>
internal sealed class ExternalEventsEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var events = app.MapGroup("/jarvis/events").WithTags("External events");

        events.MapGet("/", async (string? scope, string? householdId, string? since, string? limit, ClaimsPrincipal principal, IOptions<JwtOptions> jwt, ICurrentUser user, ISender sender, IEventStreamRegistry streams, CancellationToken ct) =>
        {
            if (Allowed(principal, jwt.Value, user, streams, c => c.Read) is not { } caller)
            {
                return Refused();
            }

            int? size = null;
            if (!string.IsNullOrEmpty(limit))
            {
                size = int.TryParse(limit, out var parsed) ? parsed : 0;
            }

            return (await sender.Send(new ListBusEventsQuery(user.RequiredUserId, scope, householdId, since, size, caller.Grant), ct)).ToHttpResult();
        })
            .Produces<IReadOnlyList<BusEventView>>();

        events.MapGet("/stream", async (string? scope, string? householdId, string? since, HttpRequest request, ClaimsPrincipal principal, IOptions<JwtOptions> jwt, ICurrentUser user, ISender sender, IEventStreamRegistry streams, IConfiguration configuration, TimeProvider time, CancellationToken ct) =>
        {
            if (Allowed(principal, jwt.Value, user, streams, c => c.Read) is not { } caller)
            {
                return Refused();
            }

            // The query is checked, and refused, exactly as the history's; the stream then keeps to it.
            var check = await sender.Send(new ListBusEventsQuery(user.RequiredUserId, scope, householdId, since, 1, caller.Grant), ct);
            if (check.IsFailed)
            {
                return check.ToHttpResult();
            }

            var header = request.Headers["Last-Event-ID"].ToString();
            var last = Guid.TryParse(string.IsNullOrEmpty(header) ? since : header, out var id) ? id : (Guid?)null;
            return TypedResults.ServerSentEvents(BusEventsEndpoints.ReadForAsync(
                streams, sender, time, user.RequiredUserId, Narrow(caller.Grant, scope, householdId), last,
                configuration.GetValue<TimeSpan?>(BusEventsEndpoints.LifetimeSetting) ?? BusEventsEndpoints.MaxLifetime, ct));
        });

        events.MapPost("/", () => Result.Fail(EventErrors.ExternalPublishForbidden).ToHttpResult());

        var webhooks = events.MapGroup("/webhooks");

        webhooks.MapPost("/", async (RegisterWebhookRequest body, ClaimsPrincipal principal, IOptions<JwtOptions> jwt, ICurrentUser user, ISender sender, IEventStreamRegistry streams, CancellationToken ct) =>
        {
            if (Allowed(principal, jwt.Value, user, streams, c => c.Webhook) is not { } caller)
            {
                return Refused();
            }

            return (await sender.Send(
                    new RegisterWebhookCommand(
                        user.RequiredUserId, caller.ClientId, caller.Grant, caller.WebhookHost, body.Url, body.Secret, body.Scope,
                        body.HouseholdId, body.EventTypes), ct))
                .ToCreatedHttpResult(w => $"/jarvis/events/webhooks/{w.Id}");
        })
            .Produces<WebhookView>(StatusCodes.Status201Created);

        webhooks.MapGet("/", async (ClaimsPrincipal principal, IOptions<JwtOptions> jwt, ICurrentUser user, ISender sender, IEventStreamRegistry streams, CancellationToken ct) =>
        {
            if (Allowed(principal, jwt.Value, user, streams, c => c.Webhook) is not { } caller)
            {
                return Refused();
            }

            return (await sender.Send(new ListWebhooksQuery(user.RequiredUserId, caller.Grant.SessionId), ct)).ToHttpResult();
        })
            .Produces<IReadOnlyList<WebhookView>>();

        // The person may remove any of theirs with the app's own sign-in; a connected app only those of its session.
        webhooks.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal principal, IOptions<JwtOptions> jwt, ICurrentUser user, ISender sender, IEventStreamRegistry streams, CancellationToken ct) =>
        {
            Guid? sessionId = null;
            if (!principal.Claims.Any(c => c.Type == ClaimNames.Audience && c.Value == jwt.Value.Audience))
            {
                if (Allowed(principal, jwt.Value, user, streams, c => c.Webhook) is not { } caller)
                {
                    return Refused();
                }

                sessionId = caller.Grant.SessionId;
            }

            return (await sender.Send(new DeleteWebhookCommand(user.RequiredUserId, sessionId, id), ct)).ToHttpResult();
        });
    }

    private static ConnectedAppCaller? Allowed(
        ClaimsPrincipal principal, JwtOptions jwt, ICurrentUser user, IEventStreamRegistry streams, Func<ConnectedAppCaller, bool> consent) =>
        ConnectedAppCaller.From(principal, jwt.Audience) is { } caller && consent(caller)
            && !streams.IsBlocked(user.RequiredUserId) && !streams.IsSessionRevoked(caller.Grant.SessionId)
            ? caller
            : null;

    private static IResult Refused() => Result.Fail(EventErrors.ConsentRequired).ToHttpResult();

    /// <summary>The consent cut down to what the (already checked) query asks for.</summary>
    private static ExternalGrant Narrow(ExternalGrant grant, string? scope, string? householdId)
    {
        if (string.Equals(scope, "account", StringComparison.OrdinalIgnoreCase))
        {
            return grant with { HouseholdIds = [] };
        }

        if (Guid.TryParse(householdId, out var household))
        {
            grant = grant with { HouseholdIds = [household] };
        }

        return string.Equals(scope, "household", StringComparison.OrdinalIgnoreCase) ? grant with { Account = false } : grant;
    }
}

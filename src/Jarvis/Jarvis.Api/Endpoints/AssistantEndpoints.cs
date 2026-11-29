using FluentResults;
using HomeApps.BuildingBlocks.Api.Auth;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Domain.Errors;
using Jarvis.Api.Requests;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Actions.Decide;
using Jarvis.Application.Actions.ListPendingConfirmations;
using Jarvis.Application.Common;
using Jarvis.Application.Runs.Ask;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace Jarvis.Api.Endpoints;

/// <summary>
/// JARVIS without a channel (jarvis-v1.md 7): ask and get the answer with its actions, and decide on an action that
/// waits for a confirmation. A person's own token only: an assistant's is refused by the kit's guard, and connected
/// external apps cannot list or decide confirmations.
/// </summary>
internal sealed class AssistantEndpoints : IEndpoint
{
    private static readonly AppError ConnectedAppForbidden = new(
        "jarvis.forbidden",
        "Connected external apps cannot access confirmations.",
        ErrorKind.Forbidden);

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var api = app.MapVersionedGroup("/jarvis/api").WithTags("JARVIS");

        api.MapPost("/ask", async (AskRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AskCommand(user.RequiredUserId, body.Text, body.HouseholdId, "app", null, []), ct)).ToHttpResult())
            .Produces<AnswerView>();

        api.MapGet("/confirmations", async (bool? pending, HttpContext http, ICurrentUser user, ISender sender, IOptions<JwtOptions> jwt, CancellationToken ct) =>
        {
            if (IsConnectedApp(http, jwt.Value))
            {
                return Result.Fail(ConnectedAppForbidden).ToHttpResult();
            }

            if (pending.HasValue && !pending.Value)
            {
                return HttpResults.Ok(Array.Empty<ActionView>());
            }

            return (await sender.Send(new ListPendingConfirmationsQuery(user.RequiredUserId), ct)).ToHttpResult();
        })
        .Produces<IReadOnlyList<ActionView>>();

        api.MapPost("/confirmations/{id:guid}", async (Guid id, DecisionRequest body, HttpContext http, ICurrentUser user, ISender sender, IOptions<JwtOptions> jwt, CancellationToken ct) =>
        {
            if (IsConnectedApp(http, jwt.Value))
            {
                return Result.Fail(ConnectedAppForbidden).ToHttpResult();
            }

            return (await sender.Send(new DecideCommand(user.RequiredUserId, id, body.Approve, body.Remember), ct)).ToHttpResult();
        })
        .Produces<ActionView>();

        // The list is the person's own: no AllowAssistant(), so an assistant's token is refused by the kit's guard (spec 2.14).
        api.MapGet("/preapproved-tools", async (HttpContext http, ICurrentUser user, IPreApprovedToolStore store, IOptions<JwtOptions> jwt, CancellationToken ct) =>
        {
            if (IsConnectedApp(http, jwt.Value))
            {
                return Result.Fail(ConnectedAppForbidden).ToHttpResult();
            }

            var list = await store.ListAsync(user.RequiredUserId, ct);
            return HttpResults.Ok(list.Select(x => new PreApprovedToolView(x.ToolName, x.CreatedAt)).ToList());
        })
        .Produces<IReadOnlyList<PreApprovedToolView>>();

        api.MapDelete("/preapproved-tools/{tool}", async (string tool, HttpContext http, ICurrentUser user, IPreApprovedToolStore store, IOptions<JwtOptions> jwt, CancellationToken ct) =>
        {
            if (IsConnectedApp(http, jwt.Value))
            {
                return Result.Fail(ConnectedAppForbidden).ToHttpResult();
            }

            await store.RemoveAsync(user.RequiredUserId, tool, ct);
            return HttpResults.NoContent();
        });
    }

    private static bool IsConnectedApp(HttpContext context, JwtOptions jwt) =>
        !context.User.Claims.Any(c =>
            (c.Type == ClaimNames.Audience || c.Type == "aud")
            && string.Equals(c.Value, jwt.Audience, StringComparison.Ordinal));
}

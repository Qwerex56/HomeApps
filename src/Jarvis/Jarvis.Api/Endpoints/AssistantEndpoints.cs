using Jarvis.Application.Actions.ListActionLog;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Application.Abstractions;
using Jarvis.Api.Requests;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Actions.Decide;
using Jarvis.Application.Actions.ListPendingConfirmations;
using Jarvis.Application.Common;
using Jarvis.Application.Runs.Ask;
using MediatR;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace Jarvis.Api.Endpoints;

/// <summary>
/// JARVIS without a channel (jarvis-v1.md 7): ask and get the answer with its actions, and decide on an action that
/// waits for a confirmation. A person's own token only: an assistant's is refused by the kit's guard, and connected
/// external apps are refused on every route (<see cref="FirstPartyOnly"/>).
/// </summary>
internal sealed class AssistantEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var api = app.MapVersionedGroup("/jarvis/api").WithTags("JARVIS").RequireFirstParty();

        api.MapPost("/ask", async (AskRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new AskCommand(user.RequiredUserId, body.Text, body.HouseholdId, "app", null, []), ct)).ToHttpResult())
            .Produces<AnswerView>();

        api.MapGet("/confirmations", async (bool? pending, ICurrentUser user, ISender sender, CancellationToken ct) =>
        {
            if (pending.HasValue && !pending.Value)
            {
                return HttpResults.Ok(Array.Empty<ActionView>());
            }

            return (await sender.Send(new ListPendingConfirmationsQuery(user.RequiredUserId), ct)).ToHttpResult();
        })
        .Produces<IReadOnlyList<ActionView>>();

        api.MapPost("/confirmations/{id:guid}", async (Guid id, DecisionRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DecideCommand(user.RequiredUserId, id, body.Approve, body.Remember), ct)).ToHttpResult())
            .Produces<ActionView>();

        api.MapGet("/actions", async (Guid? householdId, int? limit, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListActionLogQuery(user.RequiredUserId, householdId, limit), ct)).ToHttpResult())
            .Produces<IReadOnlyList<ActionLogView>>();

        // The list is the person's own: no AllowAssistant(), so an assistant's token is refused by the kit's guard (spec 2.14).
        api.MapGet("/preapproved-tools", async (ICurrentUser user, IPreApprovedToolStore store, CancellationToken ct) =>
        {
            var list = await store.ListAsync(user.RequiredUserId, ct);
            return HttpResults.Ok(list.Select(x => new PreApprovedToolView(x.ToolName, x.CreatedAt)).ToList());
        })
        .Produces<IReadOnlyList<PreApprovedToolView>>();

        api.MapDelete("/preapproved-tools/{tool}", async (string tool, ICurrentUser user, IPreApprovedToolStore store, CancellationToken ct) =>
        {
            await store.RemoveAsync(user.RequiredUserId, tool, ct);
            return HttpResults.NoContent();
        });
    }
}

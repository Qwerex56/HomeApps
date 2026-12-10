using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Application.Abstractions;
using Jarvis.Api.Requests;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.DecideApproval;
using Jarvis.Application.Automations.DeleteAutomation;
using Jarvis.Application.Automations.DryRun;
using Jarvis.Application.Automations.GetCatalog;
using Jarvis.Application.Automations.ListAutomations;
using Jarvis.Application.Automations.ListRuns;
using Jarvis.Application.Automations.RunManual;
using Jarvis.Application.Automations.SampleTool;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Application.Automations.ToggleAutomation;
using Jarvis.Infrastructure.Automations;
using MediatR;

namespace Jarvis.Api.Endpoints;

/// <summary>household-events 2.18–2.29: the app's automations. A person's own first-party token only.</summary>
internal sealed class AutomationEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var api = app.MapVersionedGroup("/jarvis/api").MapGroup("/automations").WithTags("Automations").RequireFirstParty();

        api.MapGet("/catalog", async (Guid? householdId, string? kind, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCatalogQuery(user.RequiredUserId, householdId, kind), ct)).ToHttpResult())
            .Produces<AutomationCatalogView>();

        api.MapPost("/catalog/sample", async (SampleToolRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SampleToolCommand(user.RequiredUserId, body.HouseholdId, body.Tool, body.Args), ct)).ToHttpResult())
            .Produces<SampleSchemaView>();

        api.MapGet("/", async (Guid? householdId, string? kind, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListAutomationsQuery(user.RequiredUserId, householdId, kind), ct)).ToHttpResult())
            .Produces<IReadOnlyList<AutomationView>>();

        api.MapPost("/", async (SaveAutomationRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(Save(user.RequiredUserId, null, body), ct)).ToCreatedHttpResult(v => $"/jarvis/api/v1/automations/{v.Id}"))
            .Produces<AutomationView>(StatusCodes.Status201Created);

        api.MapPost("/{id:guid}/run", async (Guid id, RunAutomationRequest? body, ICurrentUser user, AutomationExecutor executor, CancellationToken ct) =>
            (await executor.RunManualAsync(new RunManualCommand(user.RequiredUserId, id, body?.Inputs), ct)).ToHttpResult())
            .Produces<AutomationRunResultView>();

        api.MapPost("/dry-run", async (DryRunAutomationRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(
                new DryRunCommand(
                    user.RequiredUserId, body.AutomationId, body.HouseholdId, body.Scope, body.Kind, body.Graph, body.SampleEventId, body.Inputs),
                ct)).ToHttpResult())
            .Produces<AutomationRunResultView>();

        api.MapPut("/{id:guid}", async (Guid id, SaveAutomationRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(Save(user.RequiredUserId, id, body), ct)).ToHttpResult())
            .Produces<AutomationView>();

        api.MapPatch("/{id:guid}/enabled", async (Guid id, ToggleAutomationRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ToggleAutomationCommand(user.RequiredUserId, id, body.Enabled), ct)).ToHttpResult())
            .Produces<AutomationView>();

        api.MapPost("/{id:guid}/decide", async (Guid id, DecideAutomationRequest body, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DecideApprovalCommand(user.RequiredUserId, id, body.Approve, body.Reason, SeenAt: body.ExpectedUpdatedAt), ct)).ToHttpResult())
            .Produces<AutomationView>();

        api.MapDelete("/{id:guid}", async (Guid id, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DeleteAutomationCommand(user.RequiredUserId, id), ct)).ToHttpResult());

        api.MapGet("/{id:guid}/runs", async (Guid id, int? limit, ICurrentUser user, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListRunsQuery(user.RequiredUserId, id, limit), ct)).ToHttpResult())
            .Produces<IReadOnlyList<AutomationRunView>>();
    }

    private static SaveAutomationCommand Save(Guid userId, Guid? id, SaveAutomationRequest body) => new(
        userId, id, body.Scope, body.HouseholdId, body.Name, body.Graph, body.ConfirmActions, body.Kind, body.AllowMembersToRun,
        body.AllowGuests, body.ExpectedUpdatedAt);
}

using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using Households.Api.Http;
using Households.Api.Requests;
using Households.Application.Admin;
using Households.Application.Admin.GetServerSettings;
using Households.Application.Admin.UpdateServerSettings;
using Households.Application.Common;
using MediatR;

namespace Households.Api.Endpoints;

/// <summary>
/// Q7: every household for a server Admin or Owner (D8), newest first, 50 a page; <c>before</c> is the last
/// <c>createdAt</c> of the previous page. Archiving and restoring go through <c>/households/{id}</c> like for members.
/// </summary>
internal sealed class AdminEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var admin = app.MapVersionedGroup("/admin/households").WithTags("Administration").RequireAuthorization(Policies.Admin);

        admin.MapGet("/", async (string? q, DateTimeOffset? before, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListAllHouseholdsQuery(q, before), ct)).ToHttpResult())
            .Produces<IReadOnlyList<AdminHouseholdView>>();

        admin.MapGet("/settings", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetServerSettingsQuery(), ct)).ToHttpResult())
            .Produces<HouseholdsServerSettingsView>();

        admin.MapPut("/settings", async (UpdateServerSettingsRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new UpdateServerSettingsCommand(body.MaxBusEventDays), ct)).ToHttpResult())
            .Produces<HouseholdsServerSettingsView>()
            .RequireAuthorization(Policies.Owner)
            .RequireRateLimiting(RateLimits.Changes);
    }
}

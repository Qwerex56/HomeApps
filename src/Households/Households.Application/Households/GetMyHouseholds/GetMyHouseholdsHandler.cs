using Households.Application.Abstractions;
using Households.Application.Common;
using Households.Domain.Households;
using FluentResults;
using FluentValidation;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;

namespace Households.Application.Households;

internal sealed class GetMyHouseholdsHandler(IHouseholdDirectory directory, IHouseholdRepository households, ICurrentUser currentUser, TimeProvider time)
    : IQueryHandler<GetMyHouseholdsQuery, IReadOnlyList<MyHouseholdView>>
{
    public async Task<Result<IReadOnlyList<MyHouseholdView>>> Handle(GetMyHouseholdsQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.SatelliteHouseholdId is { } satelliteOf)
        {
            return Result.Ok(await OfSatelliteAsync(satelliteOf, cancellationToken));
        }

        var items = await directory.MyHouseholdsAsync(currentUser.RequiredUserId, time.GetUtcNow(), cancellationToken);
        return items
            .Select(i => new MyHouseholdView(
                i.Id, i.Name, i.Description, i.MyRole,
                i.MyRole >= HouseholdRole.Member ? i.MemberCount : null,
                i.MyRole == HouseholdRole.Owner && i.OwnershipReceivedAt is not null))
            .ToList();
    }

    /// <summary>
    /// S13: a satellite is no member, but its own household is "its" household with the assistant's role (as in
    /// <c>members/me</c>), so services that list the caller's households (Devices' tools, JARVIS) see it too.
    /// </summary>
    private async Task<IReadOnlyList<MyHouseholdView>> OfSatelliteAsync(Guid householdId, CancellationToken cancellationToken)
    {
        var found = await households.FindAsync(householdId, cancellationToken);
        if (found.IsFailed || found.Value.AssistantRole() is not { IsSuccess: true } role)
        {
            return [];
        }

        var household = found.Value;
        return [new MyHouseholdView(household.Id, household.Name.Value, household.Description?.Value, role.Value, null, false)];
    }
}

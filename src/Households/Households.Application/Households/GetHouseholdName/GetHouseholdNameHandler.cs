using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Households.Application.Abstractions;
using Households.Application.Common;
using Households.Domain.Households;

namespace Households.Application.Households.GetHouseholdName;

internal sealed class GetHouseholdNameHandler(IHouseholdRepository households) : IQueryHandler<GetHouseholdNameQuery, HouseholdNameView>
{
    public async Task<Result<HouseholdNameView>> Handle(GetHouseholdNameQuery query, CancellationToken cancellationToken)
    {
        var found = await households.FindAsync(query.HouseholdId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult<HouseholdNameView>();
        }

        return found.Value.Status == HouseholdStatus.Archived
            ? Result.Fail<HouseholdNameView>(HouseholdErrors.NotFound)
            : new HouseholdNameView(found.Value.Name.Value);
    }
}

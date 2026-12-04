using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.ListBusEvents;

internal sealed class ListBusEventsHandler(IBusEventRepository events, IHouseholdRoles roles, TimeProvider time)
    : IQueryHandler<ListBusEventsQuery, IReadOnlyList<BusEventView>>
{
    public async Task<Result<IReadOnlyList<BusEventView>>> Handle(ListBusEventsQuery query, CancellationToken cancellationToken)
    {
        var scope = (query.Scope ?? "all").ToUpperInvariant();
        var limit = query.Limit ?? ListBusEventsQuery.DefaultLimit;
        if (scope is not ("ALL" or "ACCOUNT" or "HOUSEHOLD")
            || limit is < 1 or > ListBusEventsQuery.MaxLimit
            || !TryId(query.HouseholdId, out var householdId)
            || !TryId(query.Since, out var since)
            || (scope == "ACCOUNT" && householdId is not null))
        {
            return Result.Fail<IReadOnlyList<BusEventView>>(EventErrors.InvalidQuery);
        }

        var grant = query.Grant;
        if (grant is not null
            && ((scope == "ACCOUNT" && !grant.Account) || (householdId is { } asked && !grant.HouseholdIds.Contains(asked))))
        {
            return Result.Fail<IReadOnlyList<BusEventView>>(EventErrors.ConsentRequired);
        }

        var byRole = new Dictionary<HouseholdRole, List<Guid>>();
        if (scope != "ACCOUNT")
        {
            IReadOnlyList<Guid> households = householdId is { } one ? [one] : grant?.HouseholdIds ?? await events.ListHouseholdsAsync(cancellationToken);
            foreach (var household in households)
            {
                var role = await roles.GetRoleAsync(household, query.UserId, cancellationToken);
                if (role is null)
                {
                    if (householdId is not null)
                    {
                        return Result.Fail<IReadOnlyList<BusEventView>>(EventErrors.HouseholdNotFound);
                    }

                    continue;
                }

                var key = role == HouseholdRole.Owner ? HouseholdRole.Admin : role.Value;
                if (!byRole.TryGetValue(key, out var list))
                {
                    byRole[key] = list = [];
                }

                list.Add(household);
            }
        }

        var filter = new BusEventFilter(
            scope == "HOUSEHOLD" || grant is { Account: false } ? null : query.UserId,
            byRole.GetValueOrDefault(HouseholdRole.Guest) ?? [],
            byRole.GetValueOrDefault(HouseholdRole.Member) ?? [],
            byRole.GetValueOrDefault(HouseholdRole.Admin) ?? [],
            grant is { Location: false });
        var found = await events.ListAsync(filter, since, limit, time.GetUtcNow(), cancellationToken);
        return found.Select(BusEventView.Of).ToList();
    }

    private static bool TryId(string? text, out Guid? id)
    {
        id = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (!Guid.TryParse(text, out var parsed))
        {
            return false;
        }

        id = parsed;
        return true;
    }
}

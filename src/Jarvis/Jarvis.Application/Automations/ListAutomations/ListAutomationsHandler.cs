using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.ListAutomations;

internal sealed class ListAutomationsHandler(IAutomationRepository automations, AutomationAccess access)
    : IQueryHandler<ListAutomationsQuery, IReadOnlyList<AutomationView>>
{
    public async Task<Result<IReadOnlyList<AutomationView>>> Handle(ListAutomationsQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<Automation> found;
        if (query.HouseholdId is { } household)
        {
            var role = await access.MemberAsync(household, query.UserId, cancellationToken);
            if (role.IsFailed)
            {
                return role.ToResult();
            }

            found = await automations.ListForHouseholdAsync(household, cancellationToken);
            if (role.Value < HouseholdRole.Admin)
            {
                found = [.. found.Where(a => a.AuthorUserId == query.UserId)];
            }
        }
        else
        {
            found = await automations.ListForAccountAsync(query.UserId, cancellationToken);
        }

        var last = (await automations.ListLastRunsAsync([.. found.Select(a => a.Id)], cancellationToken))
            .GroupBy(r => r.AutomationId).ToDictionary(g => g.Key, g => g.First());
        return found.Select(a => AutomationView.Of(a, last.GetValueOrDefault(a.Id))).ToList();
    }
}

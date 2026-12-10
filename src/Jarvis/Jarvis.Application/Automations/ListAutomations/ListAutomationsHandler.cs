using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.ListAutomations;

internal sealed class ListAutomationsHandler(IAutomationRepository automations, AutomationAccess access, IKnownTriggers triggers)
    : IQueryHandler<ListAutomationsQuery, IReadOnlyList<AutomationView>>
{
    public async Task<Result<IReadOnlyList<AutomationView>>> Handle(ListAutomationsQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<Automation> found;
        HouseholdRole? role = null;
        if (query.HouseholdId is { } household)
        {
            var member = await access.MemberOrGuestAsync(household, query.UserId, cancellationToken);
            if (member.IsFailed)
            {
                return member.ToResult();
            }

            role = member.Value;
            found = await automations.ListForHouseholdAsync(household, cancellationToken);
            found = [.. found.Where(a => AutomationPermissions.IsListed(a, query.UserId, role))];
        }
        else
        {
            found = await automations.ListForAccountAsync(query.UserId, cancellationToken);
        }

        var last = (await automations.ListLastRunsAsync([.. found.Select(a => a.Id)], cancellationToken))
            .GroupBy(r => r.AutomationId).ToDictionary(g => g.Key, g => g.First());
        var views = found.Select(a => AutomationView.Of(a, query.UserId, role, last.GetValueOrDefault(a.Id))).ToList();

        // One read of the sources for the whole list, and none when no flow names a field.
        if (views.Any(v => v.CanEdit && v.Graph.Trigger is not null && AutomationWarnings.References(v.Graph).Any()))
        {
            var known = await triggers.ListAsync(query.HouseholdId, query.UserId, cancellationToken);
            views = [.. views.Select(v => v.CanEdit ? v with { Warnings = AutomationWarnings.Of(v.Graph, known) } : v)];
        }

        return views;
    }
}

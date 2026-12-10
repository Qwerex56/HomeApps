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

        // A scene's calls are checked against every automation of the same place, listed or not.
        var all = found.Any(a => a.Kind == AutomationKind.Scene)
            ? (query.HouseholdId is { } place
                ? await automations.ListForHouseholdAsync(place, cancellationToken)
                : found).ToDictionary(a => a.Id)
            : [];
        if (Enum.TryParse<AutomationKind>(query.Kind, true, out var kind))
        {
            found = [.. found.Where(a => a.Kind == kind)];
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

        return views.Select(v => v.CanEdit && v.Kind == nameof(AutomationKind.Scene)
            ? v with { Warnings = [.. v.Warnings, .. AutomationWarnings.OfScene(v.Graph, all)] }
            : v).ToList();
    }
}

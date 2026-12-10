using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.BuildingBlocks.Domain.Errors;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.FindManual;

internal sealed class FindManualHandler(IAutomationRepository automations, AutomationAccess access)
    : IQueryHandler<FindManualQuery, FoundAutomation>
{
    public async Task<Result<FoundAutomation>> Handle(FindManualQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<Automation> candidates = [];
        if (query.AutomationId is { } id)
        {
            candidates = await automations.FindAsync(id, cancellationToken) is { } one ? [one] : [];
        }
        else if (!string.IsNullOrWhiteSpace(query.Name))
        {
            candidates = await automations.ListByNameAsync(query.Name.Trim(), cancellationToken);
        }

        var runnable = new List<Automation>();
        var refused = false;
        foreach (var candidate in candidates.Where(a => (query.HouseholdId is null || a.HouseholdId == query.HouseholdId)
            && (query.OnlyHouseholdId is null || a.HouseholdId == query.OnlyHouseholdId) && a.Graph.Manual is not null))
        {
            // Someone outside learns nothing, not even that it exists.
            var found = await access.ViewAsync(candidate.Id, query.UserId, cancellationToken);
            if (found.IsFailed)
            {
                continue;
            }

            if (AutomationPermissions.CanRun(candidate, query.UserId, found.Value.Role))
            {
                runnable.Add(candidate);
            }
            else
            {
                refused = true;
            }
        }

        return runnable.Count switch
        {
            1 => new FoundAutomation(runnable[0].Id, runnable[0].HouseholdId, runnable[0].Name),
            0 => Result.Fail(refused ? EventErrors.Forbidden : AutomationErrors.NotFound),
            _ => Result.Fail(new AppError(
                "jarvis.invalid_inputs",
                $"Several automations are called that; pass automationId: {string.Join(", ", runnable.Select(a => a.Id))}.",
                ErrorKind.Validation)),
        };
    }
}

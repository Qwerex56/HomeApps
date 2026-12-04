using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.EvaluateEvent;

internal sealed class FindAutomationsHandler(IAutomationRepository automations) : IQueryHandler<FindAutomationsQuery, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(FindAutomationsQuery query, CancellationToken cancellationToken)
    {
        var signal = query.Signal;
        var household = signal.Scope == nameof(EventScope.Household);
        if (household ? signal.HouseholdId is null : signal.UserId is null)
        {
            return Result.Ok<IReadOnlyList<Guid>>([]);
        }

        return Result.Ok(await automations.ListEnabledIdsAsync(
            household ? signal.HouseholdId : null, household ? null : signal.UserId, cancellationToken));
    }
}

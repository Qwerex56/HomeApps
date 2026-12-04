using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Actions.ListActionLog;

internal sealed class ListActionLogHandler(IToolCallRepository calls, IHouseholdRoles roles, TimeProvider time)
    : IQueryHandler<ListActionLogQuery, IReadOnlyList<ActionLogView>>
{
    public async Task<Result<IReadOnlyList<ActionLogView>>> Handle(ListActionLogQuery query, CancellationToken cancellationToken)
    {
        var automations = false;
        if (query.HouseholdId is { } household)
        {
            var role = await roles.GetRoleAsync(household, query.UserId, cancellationToken);
            if (role is null or HouseholdRole.Guest)
            {
                return Result.Fail(EventErrors.Forbidden);
            }

            automations = role >= HouseholdRole.Admin;
        }

        var found = await calls.ListLogAsync(
            query.UserId, query.HouseholdId, automations, Math.Clamp(query.Limit ?? 50, 1, 200), cancellationToken);
        var now = time.GetUtcNow();
        return found.Select(c => new ActionLogView(
            c.Id, c.Tool, c.StatusAt(now).ToString(), c.ReadOnly, c.CalledAt, c.UserId, c.HouseholdId, c.Arguments, c.Result,
            c.AutomationId, c.AutomationName)).ToList();
    }
}

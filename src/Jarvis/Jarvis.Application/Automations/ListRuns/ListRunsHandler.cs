using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using System.Text.Json;
using HomeApps.Contracts.Households;
using Jarvis.Domain.Events;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.ListRuns;

internal sealed class ListRunsHandler(AutomationAccess access, IAutomationRepository automations)
    : IQueryHandler<ListRunsQuery, IReadOnlyList<AutomationRunView>>
{
    public async Task<Result<IReadOnlyList<AutomationRunView>>> Handle(ListRunsQuery query, CancellationToken cancellationToken)
    {
        var found = await access.ViewAsync(query.AutomationId, query.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var (automation, role) = found.Value;
        var canEdit = AutomationPermissions.CanEdit(automation, query.UserId, role);

        // 2.32, 2.36: a Guest reads no history; a Member who may only run it reads it without the data summaries.
        if (!canEdit && !(role == HouseholdRole.Member && AutomationPermissions.CanRun(automation, query.UserId, role)))
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        var runs = await automations.ListRunsAsync(query.AutomationId, Math.Clamp(query.Limit ?? 50, 1, 200), cancellationToken);
        return runs.Select(r =>
        {
            var steps = r.StepsJson is null ? [] : JsonSerializer.Deserialize<List<RunStepRecord>>(r.StepsJson, FlowDefinition.Json)!;
            return new AutomationRunView(
                r.Id, r.Status.ToString(), canEdit ? r.Summary : null, r.Error, r.StartedAt, r.FinishedAt,
                canEdit ? steps : [.. steps.Select(s => s with { Summary = null })], r.TriggeredByUserId, r.TriggeredVia);
        }).ToList();
    }
}

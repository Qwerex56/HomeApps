using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using System.Text.Json;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.ListRuns;

internal sealed class ListRunsHandler(AutomationAccess access, IAutomationRepository automations)
    : IQueryHandler<ListRunsQuery, IReadOnlyList<AutomationRunView>>
{
    public async Task<Result<IReadOnlyList<AutomationRunView>>> Handle(ListRunsQuery query, CancellationToken cancellationToken)
    {
        var found = await access.ManageAsync(query.AutomationId, query.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var runs = await automations.ListRunsAsync(query.AutomationId, Math.Clamp(query.Limit ?? 50, 1, 200), cancellationToken);
        return runs.Select(r => new AutomationRunView(r.Id, r.Status.ToString(), r.Summary, r.Error, r.StartedAt, r.FinishedAt,
            r.StepsJson is null ? [] : JsonSerializer.Deserialize<List<RunStepRecord>>(r.StepsJson, FlowDefinition.Json)!)).ToList();
    }
}

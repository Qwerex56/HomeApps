using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.RunManual;

/// <summary>
/// The person needs the right to press the button; the actions then run with the rights the automation was saved or
/// approved with (2.8).
/// </summary>
internal sealed class RunManualHandler(
    AutomationAccess access, IHouseholdCeilings ceilings, AutomationRunner runner, IAutomationThrottle throttle, JarvisNode jarvis,
    TimeProvider time)
    : ICommandHandler<RunManualCommand, AutomationRunResultView>
{
    public async Task<Result<AutomationRunResultView>> Handle(RunManualCommand command, CancellationToken cancellationToken)
    {
        var found = await access.ViewAsync(command.AutomationId, command.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var (automation, role) = found.Value;
        if (!AutomationPermissions.CanRun(automation, command.UserId, role))
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        if (automation is not { Enabled: true, ApprovalStatus: ApprovalStatus.Approved })
        {
            return Result.Fail(AutomationErrors.AutomationDisabled);
        }

        var graph = automation.Graph;
        if (graph.Manual!.Resolve(command.Inputs) is not { } inputs)
        {
            return Result.Fail(AutomationErrors.InvalidInputs);
        }

        if (graph.StartsOnlyWithJarvis() && await jarvis.IsUsedUpAsync(automation, cancellationToken))
        {
            return Result.Fail(AutomationErrors.JarvisDailyLimit);
        }

        if (!throttle.TryRun(automation.Id))
        {
            return Result.Fail(AutomationErrors.RateLimited);
        }

        var now = time.GetUtcNow();
        var signal = new AutomationSignal(
            Guid.CreateVersion7(now), automation.Scope.ToString(), automation.HouseholdId,
            automation.Scope == EventScope.Account ? automation.AuthorUserId : null, AutomationNotices.RunSource, "manual",
            "Uruchomienie ręczne", nameof(EventVisibility.Member), false, now, JsonSerializer.SerializeToElement(inputs),
            Satellite: command.Satellite)
        {
            From = [graph.ManualNode()!.Id],
        };

        // Once started it finishes and is recorded, also when the caller goes away; the executor has its own time limits.
        var (_, entitled) = await runner.RightsAsync(automation, CancellationToken.None);
        AutomationRun run;
        IReadOnlyList<RunStepRecord> steps = [];
        IReadOnlyDictionary<string, JsonElement> outputs = new Dictionary<string, JsonElement>();
        if (entitled)
        {
            var ceiling = automation.HouseholdId is { } household ? await ceilings.GetAsync(household, CancellationToken.None) : null;
            (run, var result) = await runner.ExecuteAsync(
                automation, graph, signal, ceiling, command.UserId, command.Via, CancellationToken.None);
            (steps, outputs) = (result.Steps, result.Outputs);
        }
        else
        {
            run = await runner.RejectAsync(automation, signal, command.UserId, command.Via, CancellationToken.None);
        }

        var canEdit = AutomationPermissions.CanEdit(automation, command.UserId, role);
        return new AutomationRunResultView(
            run.Id, run.Status.ToString(), outputs,
            canEdit ? steps : [.. steps.Select(s => s with { Summary = null })], run.Error);
    }
}

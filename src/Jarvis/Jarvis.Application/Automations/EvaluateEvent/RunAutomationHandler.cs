using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using MediatR;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Events;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.EvaluateEvent;

internal sealed class RunAutomationHandler(
    IAutomationRepository automations, IHouseholdRoles roles, IHouseholdCeilings ceilings, IAutomationTools tools,
    GraphExecutor executor, IAutomationThrottle throttle, IEventBus bus, ISender sender, TimeProvider time) : ICommandHandler<RunAutomationCommand>
{
    public async Task<Result> Handle(RunAutomationCommand command, CancellationToken cancellationToken)
    {
        var signal = command.Signal;
        var automation = await automations.FindAsync(command.AutomationId, cancellationToken);
        if (automation is not { Enabled: true, ApprovalStatus: ApprovalStatus.Approved }
            || signal.CorrelationAutomationId == automation.Id || signal.Depth >= AutomationNotices.FlowDepthLimit)
        {
            return Result.Ok();
        }

        var trigger = automation.Trigger;
        if (signal.Scope != automation.Scope.ToString()
            || (automation.Scope == EventScope.Household ? signal.HouseholdId != automation.HouseholdId : signal.UserId != automation.AuthorUserId)
            || trigger.Source != signal.Source || trigger.EventType != signal.Type
            || (trigger.DeviceId is { } device && DeviceOf(signal) != device)
            || await automations.HasRunAsync(automation.Id, signal.EventId, cancellationToken))
        {
            return Result.Ok();
        }

        var graph = automation.Graph;
        var flow = graph.Actions();
        HouseholdRole? role = null;
        var entitled = true;

        // An event the person may not see leaves no trace, not even in the compared value. Someone who lost the required
        // role goes on, so that the run is refused below (2.28).
        if (automation.HouseholdId is { } home)
        {
            var sources = new Dictionary<string, ToolSourceKind?>(StringComparer.Ordinal);
            foreach (var name in flow.All.Where(a => a.Tool is not null).Select(a => a.Tool!).Distinct())
            {
                sources[name] = (await tools.SourceOfAsync(name, cancellationToken))?.Kind;
            }

            var selfOnly = FlowDefinition.IsSelfOnly(flow, automation.EffectiveUserId, n => sources.GetValueOrDefault(n) == ToolSourceKind.HomeMix);
            role = await roles.GetRoleAsync(home, automation.EffectiveUserId, cancellationToken);
            entitled = role >= (selfOnly ? HouseholdRole.Member : HouseholdRole.Admin);
            if (entitled && (!Enum.TryParse<EventVisibility>(signal.Visibility, out var visibility)
                || !EventAudience.CanSee(role, visibility, signal.IsLocation)))
            {
                return Result.Ok();
            }
        }

        var (fires, state) = FlowDefinition.Edge(trigger, signal.Data, automation.LastTriggerStateJson, signal.Type == "device.state");
        automation.Observe(state);
        var ceiling = automation.HouseholdId is { } household ? await ceilings.GetAsync(household, cancellationToken) : null;
        var zone = ceiling is not null ? ceiling.TimeZone
            : (await automations.FindTimeZoneAsync(automation.AuthorUserId, cancellationToken))?.TimeZone;
        if (!fires || !FlowDefinition.InWindow(trigger.TimeWindow, signal.OccurredAt, Zone(zone)))
        {
            return Result.Ok();
        }

        if (!GraphExecutor.HasWork(graph, signal.Data))
        {
            return Result.Ok();
        }

        var started = time.GetUtcNow();

        // 2.28: the rights are those of now, not of the day it was saved.
        if (!entitled)
        {
            const string lost = "Osoba, z której prawami działa automatyzacja, nie ma już wymaganej roli w domu.";
            await FinishAsync(automation, signal, AutomationRunStatus.Rejected, null, lost, started, [], cancellationToken);
            await AutomationNotices.TellAsync(
                automation, "Automatyzacja wyłączona", $"{automation.Name}: {lost}", roles, bus, cancellationToken);
            return Result.Ok();
        }

        if (!throttle.TryRun(automation.Id))
        {
            return Result.Ok();
        }

        var run = await executor.RunAsync(automation, graph, signal, ceiling, cancellationToken);
        if (await FinishAsync(automation, signal, run.Status, run.Summary, run.Error, started, run.Steps, cancellationToken))
        {
            await AutomationNotices.TellAsync(
                automation, "Automatyzacja wyłączona po 5 błędach z rzędu", $"{automation.Name}: {run.Error}", roles, bus, cancellationToken);
        }

        return Result.Ok();
    }

    private async Task<bool> FinishAsync(
        Automation automation, AutomationSignal signal, AutomationRunStatus status, string? summary, string? error,
        DateTimeOffset started, IReadOnlyList<RunStepRecord> steps, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = time.GetUtcNow();
        automations.AddRun(AutomationRun.Record(automation.Id, signal.EventId, status, summary, error, started, now, steps));
        var disabled = automation.Ran(status, error, now);
        await AnnounceAsync(automation, signal, status, now, cancellationToken);
        return disabled;
    }

    /// <summary>2.38: the end of a run is itself an event, which another automation may wait for.</summary>
    private async Task AnnounceAsync(
        Automation automation, AutomationSignal signal, AutomationRunStatus status, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (status == AutomationRunStatus.Skipped)
        {
            return;
        }

        var failed = status is AutomationRunStatus.Failed or AutomationRunStatus.Rejected or AutomationRunStatus.PartialFailure;
        var data = JsonSerializer.Serialize(
            new { automationId = automation.Id, name = automation.Name, status = status.ToString(), partial = status == AutomationRunStatus.PartialFailure },
            FlowDefinition.Json);
        await sender.Send(
            new RecordBusEventCommand(
                automation.Scope, automation.HouseholdId, automation.Scope == EventScope.Account ? automation.AuthorUserId : null,
                AutomationNotices.RunSource, failed ? AutomationNotices.RunFailed : AutomationNotices.RunCompleted,
                $"{automation.Name}: {(failed ? "nie udało się" : "wykonana")}", EventVisibility.Member, now, data,
                CorrelationDepth: signal.Depth + 1, CorrelationAutomationId: automation.Id),
            cancellationToken);
    }

    private static Guid? DeviceOf(AutomationSignal signal) =>
        signal.Data is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("deviceId", out var id)
            && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var device)
            ? device
            : null;

    private static TimeZoneInfo Zone(string? id) =>
        id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : TimeZoneInfo.FindSystemTimeZoneById(AccountTimeZone.Fallback);
}

using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.EvaluateEvent;

internal sealed class RunAutomationHandler(
    IAutomationRepository automations, IHouseholdRoles roles, IHouseholdCeilings ceilings, IAutomationTools tools,
    ActionExecutor executor, IAutomationThrottle throttle, IEventBus bus, TimeProvider time) : ICommandHandler<RunAutomationCommand>
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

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

        var flow = automation.Actions;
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

        var branch = FlowDefinition.Holds(automation.Condition, signal.Data) ? flow.Then : flow.Else;
        if (branch.Count == 0)
        {
            return Result.Ok();
        }

        var started = time.GetUtcNow();

        // 2.28: the rights are those of now, not of the day it was saved.
        if (!entitled)
        {
            const string lost = "Osoba, z której prawami działa automatyzacja, nie ma już wymaganej roli w domu.";
            await FinishAsync(automation, signal, AutomationRunStatus.Rejected, null, lost, started, cancellationToken);
            await AutomationNotices.TellAsync(
                automation, "Automatyzacja wyłączona", $"{automation.Name}: {lost}", roles, bus, cancellationToken);
            return Result.Ok();
        }

        if (!throttle.TryRun(automation.Id))
        {
            return Result.Ok();
        }

        var (status, summary, error) = await executor.RunAsync(automation, branch, signal, ceiling, Timeout, cancellationToken);
        if (await FinishAsync(automation, signal, status, summary, error, started, cancellationToken))
        {
            await AutomationNotices.TellAsync(
                automation, "Automatyzacja wyłączona po 5 błędach z rzędu", $"{automation.Name}: {error}", roles, bus, cancellationToken);
        }

        return Result.Ok();
    }

    private Task<bool> FinishAsync(
        Automation automation, AutomationSignal signal, AutomationRunStatus status, string? summary, string? error,
        DateTimeOffset started, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = time.GetUtcNow();
        automations.AddRun(AutomationRun.Record(automation.Id, signal.EventId, status, summary, error, started, now));
        return Task.FromResult(automation.Ran(status, error, now));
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

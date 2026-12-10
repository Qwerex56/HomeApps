using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Events;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.EvaluateEvent;

internal sealed class RunAutomationHandler(
    IAutomationRepository automations, IHouseholdCeilings ceilings, AutomationRunner runner, IAutomationThrottle throttle,
    TimeProvider time)
    : ICommandHandler<RunAutomationCommand>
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

        if (automation.Trigger is not { } trigger
            || signal.Scope != automation.Scope.ToString()
            || (automation.Scope == EventScope.Household ? signal.HouseholdId != automation.HouseholdId : signal.UserId != automation.AuthorUserId)
            || trigger.Source != signal.Source || trigger.EventType != signal.Type
            || (trigger.DeviceId is { } device && DeviceOf(signal) != device)
            || await automations.HasRunAsync(automation.Id, signal.EventId, cancellationToken))
        {
            return Result.Ok();
        }

        var graph = automation.Graph;

        // An event the person may not see leaves no trace, not even in the compared value. Someone who lost the required
        // role goes on, so that the run is refused below (2.28).
        var (role, entitled) = await runner.RightsAsync(automation, cancellationToken);
        if (automation.HouseholdId is not null && entitled
            && (!Enum.TryParse<EventVisibility>(signal.Visibility, out var visibility) || !EventAudience.CanSee(role, visibility, signal.IsLocation)))
        {
            return Result.Ok();
        }

        var (fires, state) = FlowDefinition.Edge(trigger, signal.Data, automation.LastTriggerStateJson, signal.Type == "device.state");
        automation.Observe(state);
        var ceiling = automation.HouseholdId is { } household ? await ceilings.GetAsync(household, cancellationToken) : null;
        var zone = ceiling is not null ? ceiling.TimeZone
            : (await automations.FindTimeZoneAsync(automation.AuthorUserId, cancellationToken))?.TimeZone;
        if (!fires || !FlowDefinition.InWindow(trigger.TimeWindow, signal.OccurredAt, AutomationSchedules.Zone(zone)))
        {
            return Result.Ok();
        }

        var people = await runner.PeopleAsync(automation, graph, null, null, cancellationToken);
        var context = RunContext.Start(signal, AutomationSchedules.Zone(zone), time.GetUtcNow(), people);
        if (!GraphExecutor.HasWork(graph, signal, context.Scope))
        {
            return Result.Ok();
        }

        if (!entitled)
        {
            await runner.RejectAsync(automation, signal, null, null, cancellationToken);
        }
        else if (throttle.TryRun(automation.Id))
        {
            await runner.ExecuteAsync(automation, graph, signal, ceiling, null, null, cancellationToken);
        }

        return Result.Ok();
    }

    private static Guid? DeviceOf(AutomationSignal signal) =>
        signal.Data is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("deviceId", out var id)
            && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var device)
            ? device
            : null;
}

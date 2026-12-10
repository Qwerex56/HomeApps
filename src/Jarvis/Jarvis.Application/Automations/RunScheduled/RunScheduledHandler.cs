using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.RunScheduled;

internal sealed class RunScheduledHandler(
    IAutomationRepository automations, IHouseholdCeilings ceilings, AutomationSchedules schedules, AutomationRunner runner,
    IAutomationThrottle throttle, IUnitOfWork unitOfWork, TimeProvider time) : ICommandHandler<RunScheduledCommand>
{
    public async Task<Result> Handle(RunScheduledCommand command, CancellationToken cancellationToken)
    {
        var automation = await automations.FindAsync(command.AutomationId, cancellationToken);
        var now = time.GetUtcNow();
        if (automation is not { Enabled: true, ApprovalStatus: ApprovalStatus.Approved, NextRunAt: { } due } || due > now
            || automation.Graph.Schedules() is not { Count: > 0 } triggers)
        {
            return Result.Ok();
        }

        var zone = await schedules.ZoneAsync(automation, cancellationToken);
        var slots = triggers.Select(t => (t.Node.Id, At: t.Schedule.LatestDue(due, now, zone))).Where(s => s.At is not null).ToList();
        var slot = slots.Max(s => s.At);
        automation.Reschedule(zone, now);

        // The slot is taken before anything is done: a restart in the middle of a run does not run it again (2.11).
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (slot is not { } at)
        {
            return Result.Ok();
        }

        var eventId = ScheduleConfig.SlotId(automation.Id, at);
        var graph = automation.Graph;
        if (await automations.HasRunAsync(automation.Id, eventId, cancellationToken))
        {
            return Result.Ok();
        }

        var signal = new AutomationSignal(
            eventId, automation.Scope.ToString(), automation.HouseholdId,
            automation.Scope == EventScope.Account ? automation.AuthorUserId : null, AutomationNotices.RunSource, "schedule",
            "Uruchomienie czasowe", nameof(EventVisibility.Member), false, at, null)
        {
            From = [.. slots.Select(s => s.Id)],
        };
        var people = await runner.PeopleAsync(automation, graph, null, "schedule", cancellationToken);
        if (!GraphExecutor.HasWork(graph, signal, RunContext.Start(signal, zone, now, people).Scope))
        {
            return Result.Ok();
        }

        var (_, entitled) = await runner.RightsAsync(automation, cancellationToken);
        if (!entitled)
        {
            await runner.RejectAsync(automation, signal, null, "schedule", cancellationToken);
        }
        else if (throttle.TryRun(automation.Id))
        {
            var ceiling = automation.HouseholdId is { } household ? await ceilings.GetAsync(household, cancellationToken) : null;
            await runner.ExecuteAsync(automation, graph, signal, ceiling, null, "schedule", cancellationToken);
        }

        return Result.Ok();
    }
}

using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Events;
using Jarvis.Application.Events.ListBusEvents;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using MediatR;

namespace Jarvis.Application.Automations.DryRun;

internal sealed class DryRunHandler(
    AutomationAccess access, IHouseholdCeilings ceilings, AutomationRunner runner, GraphExecutor executor,
    AutomationSchedules schedules, IAutomationThrottle throttle, ISender sender, JarvisNode jarvis,
    TimeProvider time)
    : ICommandHandler<DryRunCommand, AutomationRunResultView>
{
    public async Task<Result<AutomationRunResultView>> Handle(DryRunCommand command, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<EventScope>(command.Scope, true, out var scope) || !Enum.IsDefined(scope)
            || (scope == EventScope.Household) != (command.HouseholdId is not null))
        {
            return Result.Fail(AutomationErrors.Invalid);
        }

        Automation? saved = null;
        if (command.AutomationId is { } id)
        {
            var found = await access.ManageAsync(id, command.UserId, cancellationToken);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            saved = found.Value.Automation;
            if (saved.Scope != scope || saved.HouseholdId != command.HouseholdId)
            {
                return Result.Fail(AutomationErrors.Invalid);
            }
        }
        else if (command.HouseholdId is { } home)
        {
            var member = await access.MemberAsync(home, command.UserId, cancellationToken);
            if (member.IsFailed)
            {
                return member.ToResult();
            }
        }

        var kind = AutomationKind.Automation;
        if (command.Kind is not null && (!Enum.TryParse(command.Kind, true, out kind) || !Enum.IsDefined(kind)))
        {
            return Result.Fail(AutomationErrors.Invalid);
        }

        var graph = command.Graph!;
        var problems = GraphValidator.Validate(graph, kind);
        if (problems.Count > 0)
        {
            return Result.Fail(problems.Select(p => AutomationErrors.InvalidNode(p.NodeId, p.Message)));
        }

        if (!string.Equals(graph.TriggerScope, scope.ToString(), StringComparison.Ordinal))
        {
            return Result.Fail(AutomationErrors.Invalid);
        }

        var signal = await SignalAsync(command, scope, graph, cancellationToken);
        if (signal.IsFailed)
        {
            return signal.ToResult();
        }

        var now = time.GetUtcNow();
        var trial = Automation.Trial(saved, scope, command.HouseholdId, command.UserId, graph, now, kind);
        if (graph.StartsOnlyWithJarvis() && await jarvis.IsUsedUpAsync(trial, cancellationToken))
        {
            return Result.Fail(AutomationErrors.JarvisDailyLimit);
        }

        // A flow not yet saved is braked by who tries it.
        if (!throttle.TryRun(command.AutomationId ?? command.UserId))
        {
            return Result.Fail(AutomationErrors.RateLimited);
        }

        var ceiling = command.HouseholdId is { } household ? await ceilings.GetAsync(household, cancellationToken) : null;
        var people = await runner.PeopleAsync(trial, graph, command.UserId, "app", cancellationToken);
        // A scene with several triggers is tried from its first.
        var context = RunContext.Start(signal.Value, await schedules.ZoneAsync(trial, cancellationToken), now, people);
        var result = await executor.RunAsync(trial, graph, signal.Value, ceiling, context, cancellationToken, dryRun: true);
        return new AutomationRunResultView(Guid.Empty, result.Status.ToString(), result.Outputs, result.Steps, result.Error);
    }

    /// <summary>What starts the trial: the parameters, the time, a real event the person may see, or sample data.</summary>
    private async Task<Result<AutomationSignal>> SignalAsync(
        DryRunCommand command, EventScope scope, AutomationGraph graph, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var account = scope == EventScope.Account ? command.UserId : (Guid?)null;
        AutomationSignal Own(string source, string type, JsonElement data) => new(
            Guid.CreateVersion7(now), scope.ToString(), command.HouseholdId, account, source, type, "Próba",
            nameof(EventVisibility.Member), false, now, data);
        Result<AutomationSignal> Bad(string message) => Result.Fail(AutomationErrors.InvalidNode(graph.TriggerNode!.Id, message));

        if (graph.TriggerNode!.Type == GraphNode.TriggerManual && graph.Manual is { } manual)
        {
            return manual.Resolve(command.Inputs) is { } inputs
                ? Own(AutomationNotices.RunSource, "manual", JsonSerializer.SerializeToElement(inputs))
                : Bad("The parameters of the run are not valid.");
        }

        if (graph.TriggerNode.Type != GraphNode.TriggerEvent || graph.Trigger is not { } trigger)
        {
            return Own(AutomationNotices.RunSource, "schedule", JsonSerializer.SerializeToElement(new { }));
        }

        if (command.SampleEventId is not { } eventId)
        {
            return Own(
                trigger.Source, trigger.EventType,
                JsonSerializer.SerializeToElement(command.Inputs ?? new Dictionary<string, JsonElement>()));
        }

        var listed = await sender.Send(
            new ListBusEventsQuery(
                command.UserId, scope == EventScope.Household ? "household" : "account", command.HouseholdId?.ToString(),
                Limit: ListBusEventsQuery.MaxLimit),
            cancellationToken);
        if (listed.IsFailed)
        {
            return listed.ToResult();
        }

        BusEventView? found = listed.Value.FirstOrDefault(e => e.Id == eventId);
        return found is not null && found.Source == trigger.Source && found.Type == trigger.EventType
            ? new AutomationSignal(
                eventId, found.Scope, found.HouseholdId, found.UserId, found.Source, found.Type, found.Summary, found.Visibility,
                found.IsLocation, found.OccurredAt, found.Data)
            : Bad("There is no such event of this trigger.");
    }
}

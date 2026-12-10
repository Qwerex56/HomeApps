using System.Text.Json;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using MediatR;

namespace Jarvis.Application.Automations;

/// <summary>What every run does, whichever trigger started it: the rights of now, the nodes, the history and the news.</summary>
internal sealed class AutomationRunner(
    IAutomationRepository automations, IHouseholdRoles roles, IAutomationTools tools, GraphExecutor executor, IEventBus bus,
    ISender sender, TimeProvider time)
{
    private const string RightsLost = "Osoba, z której prawami działa automatyzacja, nie ma już wymaganej roli w domu.";

    /// <summary>2.28: whether <see cref="Automation.EffectiveUserId"/> still has the role the actions need.</summary>
    public async Task<(HouseholdRole? Role, bool Entitled)> RightsAsync(Automation automation, CancellationToken cancellationToken)
    {
        if (automation.HouseholdId is not { } home)
        {
            return (null, true);
        }

        var flow = automation.Actions;
        var sources = new Dictionary<string, ToolSourceKind?>(StringComparer.Ordinal);
        foreach (var name in flow.All.Where(a => a.Tool is not null).Select(a => a.Tool!).Distinct())
        {
            sources[name] = (await tools.SourceOfAsync(name, cancellationToken))?.Kind;
        }

        var selfOnly = FlowDefinition.IsSelfOnly(flow, automation.EffectiveUserId, n => sources.GetValueOrDefault(n) == ToolSourceKind.HomeMix);
        var role = await roles.GetRoleAsync(home, automation.EffectiveUserId, cancellationToken);
        return (role, role >= (selfOnly ? HouseholdRole.Member : HouseholdRole.Admin));
    }

    /// <summary>The run is refused: the flow goes off and the admins hear why.</summary>
    public async Task<AutomationRun> RejectAsync(
        Automation automation, AutomationSignal signal, Guid? by, string? via, CancellationToken cancellationToken)
    {
        var (run, _) = await FinishAsync(
            automation, signal, AutomationRunStatus.Rejected, null, RightsLost, time.GetUtcNow(), [], by, via, cancellationToken);
        await AutomationNotices.TellAsync(
            automation, "Automatyzacja wyłączona", $"{automation.Name}: {RightsLost}", roles, bus, cancellationToken);
        return run;
    }

    public async Task<(AutomationRun Run, IReadOnlyList<RunStepRecord> Steps)> ExecuteAsync(
        Automation automation, AutomationGraph graph, AutomationSignal signal, HouseholdCeiling? ceiling, Guid? by, string? via,
        CancellationToken cancellationToken)
    {
        var started = time.GetUtcNow();
        var result = await executor.RunAsync(automation, graph, signal, ceiling, cancellationToken);
        var (run, disabled) = await FinishAsync(
            automation, signal, result.Status, result.Summary, result.Error, started, result.Steps, by, via, cancellationToken);
        if (disabled)
        {
            await AutomationNotices.TellAsync(
                automation, "Automatyzacja wyłączona po 5 błędach z rzędu", $"{automation.Name}: {result.Error}", roles, bus, cancellationToken);
        }

        return (run, result.Steps);
    }

    private async Task<(AutomationRun Run, bool Disabled)> FinishAsync(
        Automation automation, AutomationSignal signal, AutomationRunStatus status, string? summary, string? error,
        DateTimeOffset started, IReadOnlyList<RunStepRecord> steps, Guid? by, string? via, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = time.GetUtcNow();
        var run = AutomationRun.Record(automation.Id, signal.EventId, status, summary, error, started, now, steps, by, via);
        automations.AddRun(run);
        var disabled = automation.Ran(status, error, now);
        await AnnounceAsync(automation, signal, status, now, cancellationToken);
        return (run, disabled);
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
}

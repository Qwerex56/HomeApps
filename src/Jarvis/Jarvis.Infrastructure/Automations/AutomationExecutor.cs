using System.Collections.Concurrent;
using System.Text.Json;
using FluentResults;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.RunChild;
using Jarvis.Application.Automations.EvaluateEvent;
using Jarvis.Application.Automations.RunManual;
using Jarvis.Application.Automations.RunScheduled;
using Jarvis.Domain.Automations;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jarvis.Infrastructure.Automations;

/// <summary>
/// Runs the automations an event concerns, each in a scope and transaction of its own and one event at a time per
/// automation, so the compared value and the run are saved together before the next event is looked at.
/// </summary>
public sealed partial class AutomationExecutor(IServiceScopeFactory scopes, ILogger<AutomationExecutor> logger) : IAutomationCalls
{
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _gates = new();

    public async Task HandleAsync(AutomationSignal signal, CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> found;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new FindAutomationsQuery(signal), cancellationToken);
            found = result.IsSuccess ? result.Value : [];
        }

        await Task.WhenAll(found.Select(id => RunAsync(id, new RunAutomationCommand(id, signal), signal.EventId, cancellationToken)));
    }

    /// <summary>A person's run waits its turn behind the other runs of the same automation.</summary>
    public async Task<Result<AutomationRunResultView>> RunManualAsync(RunManualCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var gate = _gates.GetOrAdd(command.AutomationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            // Past the gate the run is carried out and saved even if the caller goes away.
            return await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, CancellationToken.None);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>A scene's call takes the called automation's turn like any other run of it.</summary>
    public async Task<ChildRunResult> RunChildAsync(RunChildCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var gate = _gates.GetOrAdd(command.AutomationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, CancellationToken.None);
            return result.Value;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The scene goes on: its other branches have nothing to do with this one.
            LogNotRun(command.AutomationId, command.ParentRunId, exception);
            return new ChildRunResult(null, AutomationRunStatus.Failed, new Dictionary<string, JsonElement>(), "automatyzacja nie mogła się wykonać.");
        }
        finally
        {
            gate.Release();
        }
    }

    public Task RunScheduledAsync(Guid automationId, CancellationToken cancellationToken) =>
        RunAsync(automationId, new RunScheduledCommand(automationId), Guid.Empty, cancellationToken);

    private async Task RunAsync(Guid automationId, IRequest<Result> command, Guid eventId, CancellationToken cancellationToken)
    {
        var gate = _gates.GetOrAdd(automationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Not thrown on: a redelivery would run the other automations' actions again.
            LogNotRun(automationId, eventId, exception);
        }
        finally
        {
            gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Automation {AutomationId} did not run for event {EventId}.")]
    private partial void LogNotRun(Guid automationId, Guid eventId, Exception exception);
}

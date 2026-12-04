using System.Collections.Concurrent;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.EvaluateEvent;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jarvis.Infrastructure.Automations;

/// <summary>
/// Runs the automations an event concerns, each in a scope and transaction of its own and one event at a time per
/// automation, so the compared value and the run are saved together before the next event is looked at.
/// </summary>
public sealed partial class AutomationExecutor(IServiceScopeFactory scopes, ILogger<AutomationExecutor> logger)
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

        await Task.WhenAll(found.Select(id => RunAsync(id, signal, cancellationToken)));
    }

    private async Task RunAsync(Guid automationId, AutomationSignal signal, CancellationToken cancellationToken)
    {
        var gate = _gates.GetOrAdd(automationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RunAutomationCommand(automationId, signal), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Not thrown on: a redelivery would run the other automations' actions again.
            LogNotRun(automationId, signal.EventId, exception);
        }
        finally
        {
            gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Automation {AutomationId} did not run for event {EventId}.")]
    private partial void LogNotRun(Guid automationId, Guid eventId, Exception exception);
}

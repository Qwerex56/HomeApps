using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jarvis.Infrastructure.Automations;

/// <summary>automations 2.10, 2.11: every 30 seconds starts the automations whose time has come.</summary>
internal sealed partial class ScheduledAutomationWorker(
    IServiceScopeFactory scopes, AutomationExecutor executor, TimeProvider time, ILogger<ScheduledAutomationWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        IReadOnlyList<Automation> due;
        await using (var scope = scopes.CreateAsyncScope())
        {
            due = await scope.ServiceProvider.GetRequiredService<IAutomationRepository>().ListDueScheduledAsync(now, cancellationToken);
        }

        await Task.WhenAll(due.Where(a => a.NextRunAt + ScheduleConfig.Spread(a.Id) <= now)
            .Select(a => executor.RunScheduledAsync(a.Id, cancellationToken)));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled automations were not looked at.")]
    private partial void LogFailed(Exception exception);
}

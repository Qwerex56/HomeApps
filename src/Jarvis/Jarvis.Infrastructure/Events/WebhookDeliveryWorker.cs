using System.Threading.Channels;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.DeliverWebhook;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// household-events 2.15, D8: sends queued events to webhooks, retrying with growing pauses. The queue is in memory and
/// bounded: what waits is lost on a restart, and a receiver can catch up through <c>GET /jarvis/events</c>.
/// </summary>
internal sealed partial class WebhookDeliveryWorker(IServiceScopeFactory scopes, TimeProvider time, ILogger<WebhookDeliveryWorker> logger)
    : BackgroundService, IWebhookQueue
{
    internal const int Capacity = 1000;
    private const int Parallel = 8;

    internal static readonly IReadOnlyList<TimeSpan> Pauses =
        [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30)];

    private readonly Channel<(Guid WebhookId, BusEventView Event)> _queue = Channel.CreateUnbounded<(Guid, BusEventView)>();
    private readonly SemaphoreSlim _sending = new(Parallel);
    private int _pending;

    public void Enqueue(Guid webhookId, BusEventView busEvent)
    {
        if (Interlocked.Increment(ref _pending) > Capacity)
        {
            Interlocked.Decrement(ref _pending);
            LogDropped(webhookId);
            return;
        }

        _queue.Writer.TryWrite((webhookId, busEvent));
    }

    public override void Dispose()
    {
        _sending.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var (webhookId, busEvent) in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            // Each delivery waits through its own pauses; only the sending is limited.
            _ = DeliverAsync(webhookId, busEvent, stoppingToken);
        }
    }

    internal async Task DeliverAsync(Guid webhookId, BusEventView busEvent, CancellationToken cancellationToken)
    {
        try
        {
            for (var attempt = 0; attempt <= Pauses.Count; attempt++)
            {
                if (!await AttemptAsync(webhookId, busEvent, attempt == Pauses.Count, cancellationToken))
                {
                    return;
                }

                await Task.Delay(Pauses[attempt], time, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The service is stopping.
        }
#pragma warning disable CA1031 // A detached delivery has nobody to throw to.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(webhookId, exception);
        }
        finally
        {
            Interlocked.Decrement(ref _pending);
        }
    }

    private async Task<bool> AttemptAsync(Guid webhookId, BusEventView busEvent, bool last, CancellationToken cancellationToken)
    {
        await _sending.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new DeliverWebhookCommand(webhookId, busEvent, last), cancellationToken);
            return result.IsSuccess && result.Value;
        }
        finally
        {
            _sending.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Too many webhook deliveries are waiting; one for webhook {WebhookId} is dropped.")]
    private partial void LogDropped(Guid webhookId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivering to webhook {WebhookId} failed.")]
    private partial void LogFailed(Guid webhookId, Exception exception);
}

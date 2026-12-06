using Jarvis.Application.Events;

namespace Jarvis.Application.Abstractions;

/// <summary>Deliveries waiting to be sent.</summary>
public interface IWebhookQueue
{
    void Enqueue(Guid webhookId, BusEventView busEvent);
}

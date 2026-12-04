using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Events.DeliverWebhook;

/// <summary>
/// household-events 2.15, 2.17: one attempt to deliver an event, after checking again that it may still be sent. The
/// answer is whether to try again; <paramref name="LastAttempt"/> counts a failure against the webhook.
/// </summary>
public sealed record DeliverWebhookCommand(Guid WebhookId, BusEventView Event, bool LastAttempt) : ICommand<bool>;

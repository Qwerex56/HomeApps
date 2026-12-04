using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.DeliverWebhook;

internal sealed class DeliverWebhookHandler(
    IEventWebhookRepository webhooks, IHouseholdRoles roles, IEventStreamRegistry streams, IWebhookSecrets secrets,
    IWebhookSender sender, IEventBus bus) : ICommandHandler<DeliverWebhookCommand, bool>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<bool>> Handle(DeliverWebhookCommand command, CancellationToken cancellationToken)
    {
        var e = command.Event;
        var webhook = await webhooks.FindAsync(command.WebhookId, cancellationToken);
        if (webhook is null || e.Id is not { } eventId
            || !webhook.Wants(e.Scope, e.HouseholdId, e.UserId, e.Type, e.IsLocation)
            || streams.IsBlocked(webhook.UserId) || streams.IsSessionRevoked(webhook.SessionId))
        {
            return false;
        }

        string? error;
        try
        {
            if (webhook.Scope == EventScope.Household
                && (!Enum.TryParse<EventVisibility>(e.Visibility, out var visibility)
                    || !EventAudience.CanSee(
                        await roles.GetRoleAsync(webhook.HouseholdId!.Value, webhook.UserId, cancellationToken), visibility, e.IsLocation)))
            {
                return false;
            }

            error = await sender.SendAsync(
                new Uri(webhook.Url), secrets.Unprotect(webhook.EncryptedSecret), eventId, JsonSerializer.Serialize(e, Json),
                cancellationToken);
        }
        catch (HouseholdRolesUnavailableException)
        {
            // Not the receiver's fault: tried again, never counted against the webhook.
            return !command.LastAttempt;
        }

        if (error is null)
        {
            webhook.Delivered();
            return false;
        }

        if (!command.LastAttempt)
        {
            return true;
        }

        if (webhook.DeliveryFailed(error))
        {
            await bus.PublishAsync(
                new NotificationRequested(
                    [webhook.UserId], "jarvis", "webhook", "Webhook wyłączony",
                    $"Webhook na adres {new Uri(webhook.Url).Host} wyłączył się po {EventWebhook.MaxFailures} nieudanych dostawach z rzędu.",
                    "/account/apps", Tag: $"webhook-{webhook.Id}"),
                cancellationToken);
        }

        return false;
    }
}

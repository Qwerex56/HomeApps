using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events.DeleteWebhook;

internal sealed class DeleteWebhookHandler(IEventWebhookRepository webhooks) : ICommandHandler<DeleteWebhookCommand>
{
    public async Task<Result> Handle(DeleteWebhookCommand command, CancellationToken cancellationToken)
    {
        var webhook = await webhooks.FindAsync(command.WebhookId, cancellationToken);
        if (webhook is null || webhook.UserId != command.UserId || (command.SessionId is { } session && webhook.SessionId != session))
        {
            return Result.Fail(EventErrors.WebhookNotFound);
        }

        webhooks.Remove(webhook);
        return Result.Ok();
    }
}

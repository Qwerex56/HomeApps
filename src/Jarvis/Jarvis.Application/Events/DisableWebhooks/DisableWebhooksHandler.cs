using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Events.DisableWebhooks;

internal sealed class DisableWebhooksHandler(IEventWebhookRepository webhooks) : ICommandHandler<DisableWebhooksCommand>
{
    public async Task<Result> Handle(DisableWebhooksCommand command, CancellationToken cancellationToken)
    {
        if (command.SessionId is { } session)
        {
            await webhooks.DisableSessionAsync(session, cancellationToken);
        }
        else if (command.UserId is { } user)
        {
            await webhooks.DisableUserAsync(user, command.HouseholdId, cancellationToken);
        }
        else if (command.HouseholdId is { } household)
        {
            await webhooks.DisableHouseholdAsync(household, cancellationToken);
        }

        return Result.Ok();
    }
}

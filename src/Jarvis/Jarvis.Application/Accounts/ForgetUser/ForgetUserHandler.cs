using Jarvis.Domain.Events;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Accounts.ForgetUser;

internal sealed class ForgetUserHandler(IRunRepository runs, IConversationRepository conversations, IPreApprovedToolStore preApprovedTools, IBusEventRepository busEvents, IEventWebhookRepository webhooks, IAutomationRepository automations, TimeProvider time, IScopedModelCleanup scopedModels, ICatalogSampleRepository samples) : ICommandHandler<ForgetUserCommand>
{
    public async Task<Result> Handle(ForgetUserCommand command, CancellationToken cancellationToken)
    {
        await runs.ForgetAsync(command.UserId, cancellationToken);
        await conversations.ForgetAsync(command.UserId, cancellationToken);
        await preApprovedTools.ForgetAsync(command.UserId, cancellationToken);
        await busEvents.ForgetAsync(command.UserId, cancellationToken);
        await webhooks.ForgetAsync(command.UserId, cancellationToken);
        await scopedModels.ForgetUserAsync(command.UserId, cancellationToken);
        await samples.ForgetUserAsync(command.UserId, cancellationToken);
        await automations.ForgetTimeZoneAsync(command.UserId, cancellationToken);
        await automations.ForgetRunsOfUserAsync(command.UserId, cancellationToken);
        foreach (var automation in await automations.ListInvolvingAsync(command.UserId, cancellationToken))
        {
            if (automation.Scope == EventScope.Account)
            {
                automations.Remove(automation);
            }
            else
            {
                automation.Disable("Konto osoby, która ją utworzyła lub zatwierdziła, usunięto.", time.GetUtcNow());
            }
        }

        return Result.Ok();
    }
}

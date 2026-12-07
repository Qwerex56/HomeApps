using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;

namespace Jarvis.Application.Housekeeping.ApplyRetention;

internal sealed class ApplyRetentionHandler(IRunRepository runs, IConversationRepository conversations,
    IBusEventRepository busEvents, IHouseholdCeilings ceilings, IAutomationRepository automations, TimeProvider time) : ICommandHandler<ApplyRetentionCommand>
{
    public async Task<Result> Handle(ApplyRetentionCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await runs.ApplyRetentionAsync(now - ApplyRetentionCommand.ContentLifetime, now - ApplyRetentionCommand.RowLifetime, cancellationToken);
        await conversations.ForgetSatelliteMessagesAsync(now - ApplyRetentionCommand.ContentLifetime, cancellationToken);
        await automations.DeleteExcessRunsAsync(now - ApplyRetentionCommand.AutomationRunLifetime, ApplyRetentionCommand.AutomationRunsKept, cancellationToken);
        await PruneBusAsync(now, cancellationToken);
        return Result.Ok();
    }

    /// <summary>
    /// household-events 2.4: an event goes at <c>min(ExpiresAt, OccurredAt + the household's days)</c>. While Households
    /// does not answer, only the first applies; a household it no longer knows keeps the default.
    /// </summary>
    private async Task PruneBusAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await busEvents.DeleteExpiredAsync(now, cancellationToken);
        foreach (var householdId in await busEvents.ListHouseholdsAsync(cancellationToken))
        {
            var ceiling = await ceilings.GetAsync(householdId, cancellationToken);
            if (!ceiling.SettingsUnavailable)
            {
                var days = ceiling.BusEventDays ?? HouseholdCeiling.DefaultBusEventDays;
                await busEvents.DeleteHouseholdBeforeAsync(householdId, now - TimeSpan.FromDays(days), cancellationToken);
            }
        }
    }
}

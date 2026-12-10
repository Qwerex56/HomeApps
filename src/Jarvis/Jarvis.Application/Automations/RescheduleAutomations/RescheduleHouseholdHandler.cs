using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Automations.RescheduleAutomations;

internal sealed class RescheduleHouseholdHandler(IAutomationRepository automations, TimeProvider time)
    : ICommandHandler<RescheduleHouseholdCommand>
{
    public async Task<Result> Handle(RescheduleHouseholdCommand command, CancellationToken cancellationToken)
    {
        var zone = AutomationSchedules.Zone(command.TimeZone);
        foreach (var automation in await automations.ListForHouseholdAsync(command.HouseholdId, cancellationToken))
        {
            automation.Reschedule(zone, time.GetUtcNow());
        }

        return Result.Ok();
    }
}

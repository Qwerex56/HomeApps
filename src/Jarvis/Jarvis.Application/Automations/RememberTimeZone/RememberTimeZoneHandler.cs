using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.RememberTimeZone;

internal sealed class RememberTimeZoneHandler(IAutomationRepository automations, TimeProvider time) : ICommandHandler<RememberTimeZoneCommand>
{
    public async Task<Result> Handle(RememberTimeZoneCommand command, CancellationToken cancellationToken)
    {
        // A sender that does not say leaves what is known.
        if (command.TimeZone is not { Length: > 0 and <= AccountTimeZone.MaxLength } zone)
        {
            return Result.Ok();
        }

        if (await automations.FindTimeZoneAsync(command.UserId, cancellationToken) is { } known)
        {
            known.Change(zone);
        }
        else
        {
            automations.AddTimeZone(AccountTimeZone.Of(command.UserId, zone));
        }

        foreach (var automation in await automations.ListForAccountAsync(command.UserId, cancellationToken))
        {
            automation.Reschedule(AutomationSchedules.Zone(zone), time.GetUtcNow());
        }

        return Result.Ok();
    }
}

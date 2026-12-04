using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.DisableAutomations;

internal sealed class DisableAutomationsHandler(IAutomationRepository automations, TimeProvider time)
    : ICommandHandler<DisableAutomationsCommand>
{
    public async Task<Result> Handle(DisableAutomationsCommand command, CancellationToken cancellationToken)
    {
        IReadOnlyList<Automation> found = command.HouseholdId is { } household
            ? await automations.ListForHouseholdAsync(household, cancellationToken)
            : command.UserId is not { } user ? []
            : command.AddonId is null ? await automations.ListInvolvingAsync(user, cancellationToken)
            : await automations.ListForAccountAsync(user, cancellationToken);
        foreach (var automation in found.Where(a => a.Enabled && Concerns(a, command)))
        {
            automation.Disable(command.Reason, time.GetUtcNow());
        }

        return Result.Ok();
    }

    private static bool Concerns(Automation automation, DisableAutomationsCommand command)
    {
        if (command.DeviceId is { } device)
        {
            var id = device.ToString();
            return automation.TriggerJson.Contains(id, StringComparison.OrdinalIgnoreCase)
                || automation.ActionsJson.Contains(id, StringComparison.OrdinalIgnoreCase);
        }

        return command.AddonId is not { } addon || automation.Trigger.Source == addon
            || automation.Actions.All.Any(a => a.Tool?.StartsWith($"{addon}_", StringComparison.Ordinal) == true);
    }
}

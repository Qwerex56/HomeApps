using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.DisableAutomations;

internal sealed class DisableAutomationsHandler(IAutomationRepository automations, TimeProvider time)
    : ICommandHandler<DisableAutomationsCommand>
{
    public async Task<Result> Handle(DisableAutomationsCommand command, CancellationToken cancellationToken)
    {
        IReadOnlyList<Automation> found = command.HouseholdId is { } household
            ? await automations.ListForHouseholdAsync(household, cancellationToken)
            : command.UserId is not { } user ? []
            : await automations.ListInvolvingAsync(user, cancellationToken);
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
            return automation.GraphJson.Contains(id, StringComparison.OrdinalIgnoreCase);
        }

        if (command.AddonId is not { } addon)
        {
            return true;
        }

        bool Owns(string? tool) => tool?.StartsWith($"{addon}_", StringComparison.Ordinal) == true;
        bool Uses(FlowAction action) => Owns(action.Tool) || action.Jarvis?.Tools.Any(Owns) == true;

        // A person's own add-on: of a household's automation only what calls it on that person's account is concerned.
        if (command.UserId is { } user && automation.Scope == EventScope.Household)
        {
            return automation.EffectiveUserId == user
                && automation.Actions.All.Any(a => Uses(a) && a.ArgumentHousehold() == FlowAction.MyAccount);
        }

        return automation.Graph.EventTriggers().Any(t => t.Trigger.Source == addon) || automation.Actions.All.Any(Uses);
    }
}

using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.ToggleAutomation;

internal sealed class ToggleAutomationHandler(AutomationAccess access, TimeProvider time)
    : ICommandHandler<ToggleAutomationCommand, AutomationView>
{
    public async Task<Result<AutomationView>> Handle(ToggleAutomationCommand command, CancellationToken cancellationToken)
    {
        var found = await access.ManageAsync(command.Id, command.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var (automation, role) = found.Value;

        // One that runs with someone else's rights is switched only by an admin.
        if (role < HouseholdRole.Admin && automation.EffectiveUserId != command.UserId)
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        var set = automation.SetEnabled(command.Enabled, time.GetUtcNow());
        return set.IsFailed ? set : AutomationView.Of(automation);
    }
}

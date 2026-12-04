using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.DeleteAutomation;

internal sealed class DeleteAutomationHandler(AutomationAccess access, IAutomationRepository automations, IEventBus bus, TimeProvider time)
    : ICommandHandler<DeleteAutomationCommand>
{
    public async Task<Result> Handle(DeleteAutomationCommand command, CancellationToken cancellationToken)
    {
        var found = await access.ManageAsync(command.Id, command.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var automation = found.Value.Automation;
        if (automation.ApprovalStatus == ApprovalStatus.Pending)
        {
            await AutomationApprovals.DecidedAsync(
                automation, false, command.UserId, "Automatyzację usunięto.", bus, time.GetUtcNow(), cancellationToken);
        }

        automations.Remove(automation);
        return Result.Ok();
    }
}

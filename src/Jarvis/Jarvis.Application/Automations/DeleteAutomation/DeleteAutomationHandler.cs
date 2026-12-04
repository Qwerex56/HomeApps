using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Application.Abstractions;

namespace Jarvis.Application.Automations.DeleteAutomation;

internal sealed class DeleteAutomationHandler(AutomationAccess access, IAutomationRepository automations)
    : ICommandHandler<DeleteAutomationCommand>
{
    public async Task<Result> Handle(DeleteAutomationCommand command, CancellationToken cancellationToken)
    {
        var found = await access.ManageAsync(command.Id, command.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        automations.Remove(found.Value.Automation);
        return Result.Ok();
    }
}

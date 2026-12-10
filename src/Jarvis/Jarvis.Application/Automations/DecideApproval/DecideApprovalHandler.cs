using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.DecideApproval;

internal sealed class DecideApprovalHandler(
    AutomationAccess access, AutomationSchedules schedules, IEventBus bus, TimeProvider time)
    : ICommandHandler<DecideApprovalCommand, AutomationView>
{
    public async Task<Result<AutomationView>> Handle(DecideApprovalCommand command, CancellationToken cancellationToken)
    {
        var found = await access.ManageAsync(command.Id, command.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var (automation, role) = found.Value;
        if (command.HouseholdId is { } shownIn && automation.HouseholdId != shownIn)
        {
            return Result.Fail(AutomationErrors.NotFound);
        }

        if (automation.HouseholdId is not null && role < HouseholdRole.Admin)
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        if (command.SeenAt is { } seen && automation.ChangedSince(seen))
        {
            return Result.Fail(AutomationErrors.NotPendingApproval);
        }

        var now = time.GetUtcNow();
        var decided = automation.Decide(command.Approve, command.UserId, command.Reason, now);
        if (decided.IsFailed)
        {
            return decided;
        }

        await schedules.RescheduleAsync(automation, cancellationToken);
        await AutomationApprovals.DecidedAsync(
            automation, command.Approve, command.UserId, automation.ApprovalReason, bus, now, cancellationToken);

        // 2.27: the author learns of a rejection.
        if (!command.Approve)
        {
            var why = automation.ApprovalReason is { } reason ? $" Powód: {reason}" : null;
            await bus.PublishAsync(
                new NotificationRequested(
                    [automation.AuthorUserId], "jarvis", "automation", "Automatyzacja odrzucona",
                    $"Admin nie zgodził się na „{automation.Name}”.{why}", AutomationNotices.Url(automation), automation.HouseholdId,
                    AutomationTag.Of(automation.Id, AutomationNotices.FlowDepthLimit)),
                cancellationToken);
        }

        return AutomationView.Of(automation, command.UserId, role);
    }
}

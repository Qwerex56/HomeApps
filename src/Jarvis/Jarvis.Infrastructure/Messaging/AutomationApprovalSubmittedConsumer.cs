using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.Events;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.DecideApproval;
using Jarvis.Domain.Automations;
using MassTransit;
using MediatR;

namespace Jarvis.Infrastructure.Messaging;

/// <summary>
/// household-events 2.27: a decision from a channel's card. Decided (the handler tells the channels), or, when the request
/// no longer waits, the card gets the state there really is so its buttons do not hang.
/// </summary>
public sealed class AutomationApprovalSubmittedConsumer(ISender sender, IAutomationRepository automations, IEventBus events, TimeProvider time)
    : IConsumer<AutomationApprovalSubmitted>
{
    public async Task Consume(ConsumeContext<AutomationApprovalSubmitted> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var result = await sender.Send(
            new DecideApprovalCommand(m.DecidedByUserId, m.AutomationId, m.Approved, m.Reason, m.HouseholdId, m.SubmittedAt),
            context.CancellationToken);
        if (result.IsSuccess
            || !result.Errors.OfType<AppError>().Any(e => e.Code is "jarvis.not_pending_approval" or "jarvis.automation_not_found"))
        {
            // Not theirs to decide: the card keeps what it shows.
            return;
        }

        var automation = await automations.FindAsync(m.AutomationId, context.CancellationToken);
        if (automation is { ApprovalStatus: ApprovalStatus.Pending } || (automation is not null && automation.HouseholdId != m.HouseholdId))
        {
            // A newer request waits (it brings its own card), or the card is not this household's.
            return;
        }

        await events.PublishAsync(
            new AutomationApprovalDecided(
                m.AutomationId, m.HouseholdId, automation?.ApprovalStatus == ApprovalStatus.Approved,
                automation?.EffectiveUserId ?? m.DecidedByUserId,
                automation is null ? "Tej automatyzacji już nie ma." : automation.ApprovalReason, time.GetUtcNow()),
            context.CancellationToken);
    }
}

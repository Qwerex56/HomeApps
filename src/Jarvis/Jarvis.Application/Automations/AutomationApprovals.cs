using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.Contracts.Events;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>household-events 2.27: tells admins and channels about a request, and channels that it is over.</summary>
internal static class AutomationApprovals
{
    private const int NoticeLength = 500;

    /// <summary>The notification leads to the Automations panel, where deciding always works; a chat card is extra.</summary>
    public static async Task RequestAsync(
        Automation automation, IHouseholdRoles roles, IEventBus bus, CancellationToken cancellationToken,
        IReadOnlyDictionary<Guid, string>? called = null)
    {
        if (automation.HouseholdId is not { } household)
        {
            return;
        }

        var author = await roles.GetNameAsync(household, automation.AuthorUserId, cancellationToken) ?? "Domownik";
        var summary = AutomationSummary.Of(automation, called);
        await AutomationNotices.TellAsync(
            automation, "Prośba o zgodę na automatyzację",
            Short($"{author} prosi o włączenie automatyzacji „{automation.Name}”: {summary}"), roles, bus, cancellationToken);
        await bus.PublishAsync(
            new AutomationApprovalRequested(
                automation.Id, household, automation.AuthorUserId, author, automation.Name, summary,
                await roles.ListAdminsAsync(household, cancellationToken), automation.UpdatedAt),
            cancellationToken);
    }

    private static string Short(string text) => text.Length <= NoticeLength ? text : text[..(NoticeLength - 1)] + "…";

    public static async Task DecidedAsync(
        Automation automation, bool approved, Guid by, string? reason, IEventBus bus, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (automation.HouseholdId is { } household)
        {
            await bus.PublishAsync(new AutomationApprovalDecided(automation.Id, household, approved, by, reason, now), cancellationToken);
        }
    }
}

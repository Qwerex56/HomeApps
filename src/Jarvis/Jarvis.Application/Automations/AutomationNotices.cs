using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

internal static class AutomationNotices
{
    public static string Url(Automation automation) =>
        automation.HouseholdId is { } household ? $"/homes/{household}/automations" : "/account/automations";

    /// <summary>A household's admins hear of it; for an account automation its author.</summary>
    public static async Task TellAsync(
        Automation automation, string title, string body, IHouseholdRoles roles, IEventBus bus, CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> recipients = automation.HouseholdId is { } household
            ? await roles.ListAdminsAsync(household, cancellationToken)
            : [automation.AuthorUserId];
        if (recipients.Count > 0)
        {
            await bus.PublishAsync(
                new NotificationRequested(
                    recipients, "jarvis", "automation", title, body, Url(automation), automation.HouseholdId,
                    AutomationTag.Of(automation.Id, FlowDepthLimit)),
                cancellationToken);
        }
    }

    /// <summary><c>TriggeredVia</c> of a run a scene started.</summary>
    public const string ViaScene = "scene";

    public const int FlowDepthLimit = 3;

    /// <summary>2.38: the events an automation announces when a run ends.</summary>
    public const string RunSource = "automations";
    public const string RunCompleted = "automation.run.completed";
    public const string RunFailed = "automation.run.failed";
}

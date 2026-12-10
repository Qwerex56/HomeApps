using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>automations 2.10: the hours of a flow are those of its household, or of its author's account.</summary>
internal sealed class AutomationSchedules(IAutomationRepository automations, IHouseholdCeilings ceilings, TimeProvider time)
{
    public async Task<TimeZoneInfo> ZoneAsync(Automation automation, CancellationToken cancellationToken) =>
        Zone(automation.HouseholdId is { } household
            ? (await ceilings.GetAsync(household, cancellationToken)).TimeZone
            : (await automations.FindTimeZoneAsync(automation.AuthorUserId, cancellationToken))?.TimeZone);

    public async Task RescheduleAsync(Automation automation, CancellationToken cancellationToken) =>
        automation.Reschedule(await ZoneAsync(automation, cancellationToken), time.GetUtcNow());

    public static TimeZoneInfo Zone(string? id) =>
        id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : TimeZoneInfo.FindSystemTimeZoneById(AccountTimeZone.Fallback);
}

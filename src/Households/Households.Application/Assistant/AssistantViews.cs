using Households.Application.Abstractions;
using Households.Application.Common;
using Households.Domain.Households;
using Households.Domain.Settings;

namespace Households.Application.Assistant;

/// <summary>Builds <see cref="AssistantView"/>, which also needs the server's limit and the household's time zone.</summary>
internal sealed class AssistantViews(IServerSettingsRepository serverSettings, IUserCopies users, HouseholdSettings settings)
{
    public async Task<int> MaxBusEventDaysAsync(CancellationToken cancellationToken) =>
        HouseholdsServerSettings.EffectiveMaxBusEventDays(await serverSettings.FindAsync(cancellationToken), settings.MaxBusEventDays);

    public async Task<AssistantView> OfAsync(Household household, CancellationToken cancellationToken)
    {
        var max = await MaxBusEventDaysAsync(cancellationToken);
        var owner = household.Owner is { } membership ? await users.GetAsync(membership.UserId, cancellationToken) : null;
        var a = household.Assistant;
        return new AssistantView(
            a.Enabled, a.Name, a.AccessLevel, a.ToolSources, a.EventDays, a.LocationEventDays,
            Math.Min(a.BusEventDays, max), a.AutomationsCanChange, max,
            HouseholdTimeZones.Resolve(household.TimeZone, owner?.TimeZone).TimeZone);
    }
}

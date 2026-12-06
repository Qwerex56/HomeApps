using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using Households.Application.Abstractions;
using Households.Application.Common;
using Households.Domain.Settings;

namespace Households.Application.Admin.GetServerSettings;

internal sealed class GetServerSettingsHandler(IServerSettingsRepository serverSettings, HouseholdSettings settings)
    : IQueryHandler<GetServerSettingsQuery, HouseholdsServerSettingsView>
{
    public async Task<Result<HouseholdsServerSettingsView>> Handle(GetServerSettingsQuery query, CancellationToken cancellationToken)
    {
        var stored = await serverSettings.FindAsync(cancellationToken);
        return new HouseholdsServerSettingsView(
            HouseholdsServerSettings.EffectiveMaxBusEventDays(stored, settings.MaxBusEventDays),
            HouseholdsServerSettings.EffectiveMaxBusEventDays(null, settings.MaxBusEventDays));
    }
}

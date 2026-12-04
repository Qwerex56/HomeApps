using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using Households.Application.Abstractions;
using Households.Application.Common;
using Households.Domain.Settings;

namespace Households.Application.Admin.UpdateServerSettings;

internal sealed class UpdateServerSettingsHandler(
    IServerSettingsRepository serverSettings, HouseholdSettings settings, ICurrentUser currentUser, TimeProvider time)
    : ICommandHandler<UpdateServerSettingsCommand, HouseholdsServerSettingsView>
{
    public async Task<Result<HouseholdsServerSettingsView>> Handle(UpdateServerSettingsCommand command, CancellationToken cancellationToken)
    {
        var stored = await serverSettings.FindAsync(cancellationToken);
        var changed = stored ?? HouseholdsServerSettings.Create();
        var set = changed.SetMaxBusEventDays(command.MaxBusEventDays, currentUser.RequiredUserId, time.GetUtcNow());
        if (set.IsFailed)
        {
            return set.ToResult<HouseholdsServerSettingsView>();
        }

        if (stored is null)
        {
            serverSettings.Add(changed);
        }

        return new HouseholdsServerSettingsView(
            command.MaxBusEventDays, HouseholdsServerSettings.EffectiveMaxBusEventDays(null, settings.MaxBusEventDays));
    }
}

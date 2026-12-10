using HomeApps.Contracts.Accounts;
using HomeApps.Contracts.Devices;
using HomeApps.Contracts.HomeMix;
using HomeApps.Contracts.Households;
using Jarvis.Application.Automations.DisableAutomations;
using Jarvis.Application.Automations.RememberTimeZone;
using Jarvis.Application.Automations.RescheduleAutomations;
using Jarvis.Infrastructure.Gateway;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Infrastructure.Automations;

/// <summary>household-events §4: when a device, an add-on, a household or a person goes, the automations that need it stop.</summary>
public sealed class AutomationAccessConsumer(ISender sender, IMemoryCache cache) :
    IConsumer<DeviceRemoved>,
    IConsumer<HouseholdArchived>,
    IConsumer<UserDisabled>,
    IConsumer<UserProfileUpdated>,
    IConsumer<HouseholdTimeZoneChanged>,
    IConsumer<AddonInstallationRemoved>
{
    public Task Consume(ConsumeContext<DeviceRemoved> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        return sender.Send(
            new DisableAutomationsCommand($"Usunięto urządzenie: {m.Name}.", HouseholdId: m.HouseholdId, DeviceId: m.DeviceId),
            context.CancellationToken);
    }

    public Task Consume(ConsumeContext<HouseholdArchived> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return sender.Send(
            new DisableAutomationsCommand("Dom zarchiwizowano.", HouseholdId: context.Message.HouseholdId), context.CancellationToken);
    }

    public Task Consume(ConsumeContext<UserDisabled> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return sender.Send(new DisableAutomationsCommand("Konto wyłączono.", UserId: context.Message.UserId), context.CancellationToken);
    }

    public Task Consume(ConsumeContext<UserProfileUpdated> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return sender.Send(new RememberTimeZoneCommand(context.Message.UserId, context.Message.TimeZone), context.CancellationToken);
    }

    public Task Consume(ConsumeContext<HouseholdTimeZoneChanged> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // Otherwise the next save or tick would still read the old zone.
        HouseholdsCeilings.Forget(cache, context.Message.HouseholdId);
        return sender.Send(
            new RescheduleHouseholdCommand(context.Message.HouseholdId, context.Message.TimeZone), context.CancellationToken);
    }

    public Task Consume(ConsumeContext<AddonInstallationRemoved> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = context.Message;
        var household = m.TargetKind == "Household";
        return sender.Send(
            new DisableAutomationsCommand(
                $"Usunięto dodatek {m.AddonId}.", HouseholdId: household ? m.TargetId : null, UserId: household ? null : m.TargetId,
                AddonId: m.AddonId),
            context.CancellationToken);
    }
}

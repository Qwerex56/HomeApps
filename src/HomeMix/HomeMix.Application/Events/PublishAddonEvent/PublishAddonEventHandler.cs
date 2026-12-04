using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.HomeMix;
using HomeApps.Contracts.Households;
using HomeMix.Application.Abstractions;
using HomeMix.Application.Blocks;
using HomeMix.Domain.Installations;

namespace HomeMix.Application.Events.PublishAddonEvent;

/// <summary>The scope comes from the installation, never from the add-on; only a granted type goes out, within the limit.</summary>
internal sealed class PublishAddonEventHandler(
    IInstallationRepository installations,
    IHouseholdRoles households,
    Blocklist blocklist,
    ICurrentUser currentUser,
    AddonEventLimiter limiter,
    IEventBus bus,
    TimeProvider time) : ICommandHandler<PublishAddonEventCommand>
{
    public async Task<Result> Handle(PublishAddonEventCommand command, CancellationToken cancellationToken)
    {
        var installation = await installations.FindAsync(command.InstallationId, cancellationToken);
        if (installation is null || !installation.IsActive
            || await blocklist.IsBlockedAsync(installation.AddonId, installation.PackageSha256, cancellationToken))
        {
            return Result.Fail(AddonEventErrors.NotFound);
        }

        var me = currentUser.RequiredUserId;
        if (installation.TargetKind == TargetKind.Household)
        {
            var role = await households.GetRoleAsync(installation.TargetId, cancellationToken);
            if (role is null)
            {
                return Result.Fail(AddonEventErrors.NotFound);
            }

            if (role == HouseholdRole.Guest)
            {
                return Result.Fail(AddonEventErrors.Forbidden);
            }
        }
        else if (installation.TargetId != me)
        {
            return Result.Fail(AddonEventErrors.NotFound);
        }

        if (!installation.DeclaredPublishEvents.Contains(command.Type, StringComparer.Ordinal))
        {
            return Result.Fail(AddonEventErrors.Undeclared(command.Type));
        }

        if (limiter.TryAcquire(installation.Id) is { } wait)
        {
            return Result.Fail(AddonEventErrors.RateLimited(Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))));
        }

        var data = command.Data is { ValueKind: JsonValueKind.Object } fields ? fields.GetRawText() : null;
        await bus.PublishAsync(
            new AddonEventPublished(
                installation.Id, installation.AddonId, installation.TargetKind.ToString(), installation.TargetId, me,
                command.Type, command.Summary, data, time.GetUtcNow()),
            cancellationToken);
        return Result.Ok();
    }
}

using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.HomeMix;
using HomeMix.Application.Events.PublishAddonEvent;
using HomeMix.Domain.Installations;

namespace HomeMix.Application.Events;

/// <summary>
/// Puts an installation's event on its way to the bus (household-events 2.8): a well-formed event of a granted type, within
/// the installation's limit. The scope comes from the installation. Who may ask is the caller's to check.
/// </summary>
public sealed class AddonEventPublisher(AddonEventLimiter limiter, IEventBus bus, TimeProvider time)
{
    public async Task<Result> PublishAsync(
        Installation installation, Guid actorUserId, string type, string summary, JsonElement? data, int correlationDepth,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(installation);

        var shape = new PublishAddonEventValidator().Validate(new PublishAddonEventCommand(installation.Id, type, summary, data));
        if (!shape.IsValid)
        {
            return Result.Fail(AddonEventErrors.Invalid(shape.Errors[0].ErrorMessage));
        }

        if (!installation.DeclaredPublishEvents.Contains(type, StringComparer.Ordinal))
        {
            return Result.Fail(AddonEventErrors.Undeclared(type));
        }

        if (limiter.TryAcquire(installation.Id) is { } wait)
        {
            return Result.Fail(AddonEventErrors.RateLimited(Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))));
        }

        var fields = data is { ValueKind: JsonValueKind.Object } value ? value.GetRawText() : null;
        await bus.PublishAsync(
            new AddonEventPublished(
                installation.Id, installation.AddonId, installation.TargetKind.ToString(), installation.TargetId, actorUserId,
                type, summary, fields, time.GetUtcNow(), correlationDepth),
            cancellationToken);
        return Result.Ok();
    }
}

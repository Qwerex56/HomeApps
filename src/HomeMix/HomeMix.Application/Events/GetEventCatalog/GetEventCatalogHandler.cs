using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeMix.Application.Abstractions;
using HomeMix.Application.Blocks;
using HomeMix.Domain.Installations;

namespace HomeMix.Application.Events.GetEventCatalog;

/// <summary>Only types granted to active, unblocked installations.</summary>
internal sealed class GetEventCatalogHandler(IInstallationRepository installations, IPackageRepository packages, Blocklist blocklist)
    : IQueryHandler<GetEventCatalogQuery, IReadOnlyList<AddonEventSchemaView>>
{
    public async Task<Result<IReadOnlyList<AddonEventSchemaView>>> Handle(GetEventCatalogQuery query, CancellationToken cancellationToken)
    {
        var found = new List<Installation>();
        if (query.HouseholdId is { } householdId)
        {
            found.AddRange(await installations.ListActiveAsync(InstallTarget.Household(householdId), cancellationToken));
        }

        if (query.UserId is { } userId)
        {
            found.AddRange(await installations.ListActiveAsync(InstallTarget.User(userId), cancellationToken));
        }

        var bySha = (await packages.FindManyAsync([.. found.Select(i => i.PackageSha256).Distinct()], cancellationToken))
            .ToDictionary(p => p.Sha256, StringComparer.Ordinal);
        var isBlocked = await blocklist.SnapshotAsync(cancellationToken);
        var views = new List<AddonEventSchemaView>();
        foreach (var installation in found)
        {
            if (!bySha.TryGetValue(installation.PackageSha256, out var package) || isBlocked(installation.AddonId, installation.PackageSha256))
            {
                continue;
            }

            var manifest = package.Manifest;
            views.AddRange((manifest.Events?.Publishes ?? [])
                .Where(e => installation.DeclaredPublishEvents.Contains(e.Type, StringComparer.Ordinal))
                .Select(e => new AddonEventSchemaView(
                    installation.Id, installation.AddonId, manifest.Name, installation.TargetKind.ToString(), installation.TargetId,
                    e.Type, e.Title, e.Data, manifest.Version.ToString())));
        }

        return views;
    }
}

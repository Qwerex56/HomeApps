using System.Security.Cryptography;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Settings;
using Jarvis.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Brain;

/// <summary>
/// The chain of models for one run (jarvis-model-per-scope 2.1-2.6, 2.10, 2.13). The household's settings count only for
/// a member of that household (or a satellite nobody was recognised on), so nobody borrows another household's model or
/// its "only household or server" switch. The server's model is always the last link.
/// </summary>
internal sealed class ModelChainResolver(
    JarvisDbContext db, IHouseholdRoles roles, ILlmConnection connection, IDataProtectionProvider dataProtection) : IModelChainResolver
{
    public const string KeyPurpose = "Jarvis.ScopedLlm.ApiKey";

    /// <summary>A link before the last one waits at most this long (the configured limit may be longer).</summary>
    public static readonly TimeSpan EarlyHopCap = TimeSpan.FromSeconds(10);

    public async Task<IReadOnlyList<ResolvedModelTarget>> ResolveAsync(Guid userId, Guid? householdId, bool anonymousSatellite, CancellationToken cancellationToken)
    {
        var server = await connection.CurrentAsync(cancellationToken);
        var serverHop = new ResolvedModelTarget(ScopeKind.Server, server.BaseUrl, server.Model, server.ApiKey, server.Timeout, null, true);
        var switchedOn = await db.LlmSettings.AsNoTracking().Where(s => s.Id == JarvisLlmSettings.SingleId)
            .Select(s => (bool?)s.AllowScopedModels).FirstOrDefaultAsync(cancellationToken) ?? true;
        if (!switchedOn)
        {
            return [serverHop];
        }

        var chain = new List<ResolvedModelTarget>();
        var onlyHousehold = false;
        if (householdId is { } household && (anonymousSatellite || await IsMemberAsync(household, userId, cancellationToken)))
        {
            var row = await db.HouseholdLlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.HouseholdId == household, cancellationToken);
            if (row is not null)
            {
                onlyHousehold = row.OnlyHouseholdOrServer;
                if (row.Mode == LlmMode.ExternalProvider && Usable(row.BaseUrl, row.Model))
                {
                    chain.Add(Early(ScopeKind.Household, row.BaseUrl!, row.Model!, Unprotect(row.ApiKeyProtected), row.TimeoutSeconds, null));
                }
                else if (row is { Mode: LlmMode.Desktop, ConsentStatus: DesktopConsentStatus.Approved, DesktopUserId: { } desktopUser })
                {
                    chain.Add(Early(ScopeKind.HouseholdDesktop, string.Empty, string.Empty, null, row.TimeoutSeconds, desktopUser));
                }
            }
        }

        if (!anonymousSatellite && !onlyHousehold)
        {
            var row = await db.AccountLlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
            if (row?.Mode == LlmMode.ExternalProvider && Usable(row.BaseUrl, row.Model))
            {
                chain.Add(Early(ScopeKind.Account, row.BaseUrl!, row.Model!, Unprotect(row.ApiKeyProtected), row.TimeoutSeconds, null));
            }
            else if (row?.Mode == LlmMode.Desktop)
            {
                chain.Add(Early(ScopeKind.AccountDesktop, string.Empty, string.Empty, null, row.TimeoutSeconds, userId));
            }
        }

        chain.Add(serverHop);
        return chain;
    }

    private async Task<bool> IsMemberAsync(Guid householdId, Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            return await roles.GetRoleAsync(householdId, userId, cancellationToken) is not null;
        }
        catch (HouseholdRolesUnavailableException)
        {
            // Not knowing is not a membership: the household's model is left out.
            return false;
        }
    }

    private static bool Usable(string? baseUrl, string? model) => !string.IsNullOrWhiteSpace(baseUrl) && !string.IsNullOrWhiteSpace(model);

    private static ResolvedModelTarget Early(ScopeKind kind, string baseUrl, string model, string? apiKey, int timeoutSeconds, Guid? desktopUser) =>
        new(kind, baseUrl, model, apiKey, TimeSpan.FromSeconds(timeoutSeconds) is var t && t < EarlyHopCap ? t : EarlyHopCap, desktopUser, false);

    private string? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return dataProtection.CreateProtector(KeyPurpose).Unprotect(value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

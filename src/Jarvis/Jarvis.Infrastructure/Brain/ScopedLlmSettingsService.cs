using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Settings;
using Jarvis.Infrastructure.Events;
using Jarvis.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Jarvis.Infrastructure.Brain;

/// <summary>
/// The model of a household and of a person (jarvis-model-per-scope 2.6-2.13): who may read and change it, the address
/// and key rules (no key to another host, no address inside the network), the consent of a member's computer, and the test.
/// </summary>
public sealed class ScopedLlmSettingsService(
    JarvisDbContext db, IHouseholdRoles roles, LlmSettingsStore store, IDataProtectionProvider dataProtection, ISsrfGuard guard,
    IDesktopPresence presence, OpenAiModelHealthCheck check, IEventBus bus, IConfiguration configuration, TimeProvider time)
{
    private const int MaxUrlLength = 500;
    private const int MaxModelLength = 200;
    private const int MaxKeyLength = 1000;

    private sealed record Provider(string BaseUrl, string Model, int TimeoutSeconds, string? PlainKey, string? ProtectedKey);

    // ---- household ----

    public async Task<Result<HouseholdLlmSettingsView>> GetHouseholdAsync(Guid householdId, Guid userId, CancellationToken cancellationToken)
    {
        var role = await RoleAsync(householdId, userId, cancellationToken);
        if (role is null)
        {
            return Result.Fail(JarvisErrors.HouseholdNotFound);
        }

        var row = await db.HouseholdLlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.HouseholdId == householdId, cancellationToken);
        return await HouseholdViewAsync(row, householdId, role >= HouseholdRole.Admin, cancellationToken);
    }

    public async Task<Result<HouseholdLlmSettingsView>> SaveHouseholdAsync(Guid householdId, Guid userId, ScopedLlmInput input, CancellationToken cancellationToken)
    {
        var gate = await AdminGateAsync(householdId, userId, cancellationToken);
        if (gate.IsFailed)
        {
            return gate;
        }

        var mode = ParseMode(input.Mode, household: true);
        if (mode.IsFailed)
        {
            return mode.ToResult();
        }

        var row = await db.HouseholdLlmSettings.FirstOrDefaultAsync(s => s.HouseholdId == householdId, cancellationToken);
        var isNew = row is null;
        row ??= HouseholdLlmSettings.Create(householdId, time);
        var notify = false;
        switch (mode.Value)
        {
            case LlmMode.ServerDefault:
                row.UseServer(input.OnlyHouseholdOrServer, time);
                break;
            case LlmMode.ExternalProvider:
                var provider = await ProviderAsync(input.BaseUrl, input.Model, input.ApiKey, input.TimeoutSeconds, row.BaseUrl, row.Model, row.TimeoutSeconds, row.ApiKeyProtected, cancellationToken);
                if (provider.IsFailed)
                {
                    return provider.ToResult();
                }

                var saved = row.UseProvider(provider.Value.BaseUrl, provider.Value.Model, provider.Value.TimeoutSeconds, input.OnlyHouseholdOrServer, time);
                if (saved.IsFailed)
                {
                    return saved;
                }

                row.SetApiKey(provider.Value.ProtectedKey);
                break;
            default:
                var member = await DesktopMemberAsync(householdId, input.DesktopUserId, cancellationToken);
                if (member.IsFailed)
                {
                    return member.ToResult();
                }

                if (row.UsesDesktopOf(member.Value) && row.ConsentStatus is DesktopConsentStatus.Pending or DesktopConsentStatus.Approved)
                {
                    row.SetOnlyHouseholdOrServer(input.OnlyHouseholdOrServer, time);
                }
                else
                {
                    row.RequestDesktopConsent(member.Value, userId, input.OnlyHouseholdOrServer, time);
                    notify = true;
                }

                break;
        }

        if (isNew)
        {
            db.HouseholdLlmSettings.Add(row);
        }

        if (notify)
        {
            await bus.PublishAsync(
                new NotificationRequested(
                    [row.DesktopUserId!.Value], "jarvis", "desktop-consent", "Prośba o użycie Twojego komputera",
                    "Dom chce używać modelu z Twojego komputera dla JARVIS-a. Zdecyduj w ustawieniach konta.", "/account/jarvis",
                    householdId, Tag: $"desktop-consent-{householdId}"),
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (notify)
        {
            // The name is a nicety: the save never fails for it.
            var householdName = string.Empty;
            try
            {
                householdName = await roles.GetHouseholdNameAsync(householdId, cancellationToken) ?? string.Empty;
            }
            catch (HouseholdRolesUnavailableException)
            {
            }

            await presence.NotifyConsentRequestAsync(row.DesktopUserId!.Value, householdId, householdName, cancellationToken);
        }

        return await HouseholdViewAsync(row, householdId, true, cancellationToken);
    }

    public async Task<Result<LlmCheckResult>> TestHouseholdAsync(Guid householdId, Guid userId, ScopedLlmInput? input, CancellationToken cancellationToken)
    {
        var gate = await AdminGateAsync(householdId, userId, cancellationToken);
        if (gate.IsFailed)
        {
            return gate.ToResult<LlmCheckResult>();
        }

        var row = await db.HouseholdLlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.HouseholdId == householdId, cancellationToken);
        var mode = input?.Mode is null ? Result.Ok(row?.Mode ?? LlmMode.ServerDefault) : ParseMode(input.Mode, household: true);
        if (mode.IsFailed)
        {
            return mode.ToResult<LlmCheckResult>();
        }

        if (mode.Value == LlmMode.Desktop)
        {
            var member = await DesktopMemberAsync(householdId, input?.DesktopUserId ?? row?.DesktopUserId, cancellationToken);
            if (member.IsFailed)
            {
                return member.ToResult<LlmCheckResult>();
            }

            if (row is null || !row.UsesDesktopOf(member.Value) || row.ConsentStatus != DesktopConsentStatus.Approved)
            {
                return new LlmCheckResult(false, false, "consent required");
            }

            return await RunAsync(new ResolvedModelTarget(ScopeKind.HouseholdDesktop, string.Empty, string.Empty, null, Timeout(input?.TimeoutSeconds ?? row?.TimeoutSeconds), member.Value, true), cancellationToken);
        }

        return await TestAsync(mode.Value, input, row?.BaseUrl, row?.Model, row?.TimeoutSeconds, row?.ApiKeyProtected, ScopeKind.Household, cancellationToken);
    }

    // ---- account ----

    public async Task<AccountLlmSettingsView> GetAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        var row = await db.AccountLlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        return await AccountViewAsync(row, userId, cancellationToken);
    }

    public async Task<Result<AccountLlmSettingsView>> SaveAccountAsync(Guid userId, ScopedLlmInput input, CancellationToken cancellationToken)
    {
        if (!await store.AllowScopedModelsAsync(cancellationToken))
        {
            return Result.Fail(JarvisErrors.ScopedModelsDisabled);
        }

        var mode = ParseMode(input.Mode, household: false);
        if (mode.IsFailed)
        {
            return mode.ToResult<AccountLlmSettingsView>();
        }

        var row = await db.AccountLlmSettings.FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        var isNew = row is null;
        row ??= AccountLlmSettings.Create(userId, time);
        switch (mode.Value)
        {
            case LlmMode.ServerDefault:
                row.UseServer(time);
                break;
            case LlmMode.Desktop:
                row.UseDesktop(time);
                break;
            default:
                var provider = await ProviderAsync(input.BaseUrl, input.Model, input.ApiKey, input.TimeoutSeconds, row.BaseUrl, row.Model, row.TimeoutSeconds, row.ApiKeyProtected, cancellationToken);
                if (provider.IsFailed)
                {
                    return provider.ToResult<AccountLlmSettingsView>();
                }

                var saved = row.UseProvider(provider.Value.BaseUrl, provider.Value.Model, provider.Value.TimeoutSeconds, time);
                if (saved.IsFailed)
                {
                    return saved;
                }

                row.SetApiKey(provider.Value.ProtectedKey);
                break;
        }

        if (isNew)
        {
            db.AccountLlmSettings.Add(row);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await AccountViewAsync(row, userId, cancellationToken);
    }

    public async Task<Result<LlmCheckResult>> TestAccountAsync(Guid userId, ScopedLlmInput? input, CancellationToken cancellationToken)
    {
        if (!await store.AllowScopedModelsAsync(cancellationToken))
        {
            return Result.Fail(JarvisErrors.ScopedModelsDisabled);
        }

        var row = await db.AccountLlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        var mode = input?.Mode is null ? Result.Ok(row?.Mode ?? LlmMode.ServerDefault) : ParseMode(input.Mode, household: false);
        if (mode.IsFailed)
        {
            return mode.ToResult<LlmCheckResult>();
        }

        return mode.Value == LlmMode.Desktop
            ? await RunAsync(new ResolvedModelTarget(ScopeKind.AccountDesktop, string.Empty, string.Empty, null, Timeout(input?.TimeoutSeconds ?? row?.TimeoutSeconds), userId, true), cancellationToken)
            : await TestAsync(mode.Value, input, row?.BaseUrl, row?.Model, row?.TimeoutSeconds, row?.ApiKeyProtected, ScopeKind.Account, cancellationToken);
    }

    // ---- consents ----

    public async Task<IReadOnlyList<DesktopConsentView>> ListConsentsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.HouseholdLlmSettings.AsNoTracking()
            .Where(s => s.Mode == LlmMode.Desktop && s.DesktopUserId == userId && s.ConsentStatus != DesktopConsentStatus.None)
            .OrderBy(s => s.ConsentRequestedAt)
            .Select(s => new DesktopConsentView(s.HouseholdId, s.ConsentStatus.ToString(), s.ConsentRequestedBy, s.ConsentRequestedAt, s.ConsentDecidedAt, s.OnlyHouseholdOrServer))
            .ToListAsync(cancellationToken);

    /// <summary>Only the computer's owner decides, and only the request that is still about them (4.3).</summary>
    public async Task<Result<DesktopConsentView>> DecideConsentAsync(Guid householdId, Guid userId, bool approve, CancellationToken cancellationToken)
    {
        var row = await db.HouseholdLlmSettings.FirstOrDefaultAsync(s => s.HouseholdId == householdId, cancellationToken);
        var decided = row is null ? Result.Fail(JarvisErrors.ConsentNotFound) : row.DecideDesktopConsent(userId, approve, time);
        return await ConsentAsync(row, decided, cancellationToken);
    }

    public async Task<Result<DesktopConsentView>> RevokeConsentAsync(Guid householdId, Guid userId, CancellationToken cancellationToken)
    {
        var row = await db.HouseholdLlmSettings.FirstOrDefaultAsync(s => s.HouseholdId == householdId, cancellationToken);
        var revoked = row is null ? Result.Fail(JarvisErrors.ConsentNotFound) : row.RevokeDesktopConsent(userId, time);
        return await ConsentAsync(row, revoked, cancellationToken);
    }

    private async Task<Result<DesktopConsentView>> ConsentAsync(HouseholdLlmSettings? row, Result outcome, CancellationToken cancellationToken)
    {
        if (outcome.IsFailed || row is null)
        {
            return outcome.ToResult<DesktopConsentView>();
        }

        await db.SaveChangesAsync(cancellationToken);
        return new DesktopConsentView(row.HouseholdId, row.ConsentStatus.ToString(), row.ConsentRequestedBy, row.ConsentRequestedAt, row.ConsentDecidedAt, row.OnlyHouseholdOrServer);
    }

    // ---- shared ----

    private async Task<Result<LlmCheckResult>> TestAsync(
        LlmMode mode, ScopedLlmInput? input, string? storedUrl, string? storedModel, int? storedTimeout, string? storedKey, ScopeKind kind, CancellationToken cancellationToken)
    {
        if (mode == LlmMode.ServerDefault)
        {
            return await check.CheckAsync(await store.CurrentAsync(cancellationToken), cancellationToken);
        }

        var provider = await ProviderAsync(
            input?.BaseUrl, input?.Model, input?.ApiKey, input?.TimeoutSeconds, storedUrl, storedModel, storedTimeout ?? HouseholdLlmSettings.DefaultTimeoutSeconds, storedKey, cancellationToken);
        return provider.IsFailed
            ? provider.ToResult<LlmCheckResult>()
            : await RunAsync(new ResolvedModelTarget(kind, provider.Value.BaseUrl, provider.Value.Model, provider.Value.PlainKey, Timeout(provider.Value.TimeoutSeconds), null, true), cancellationToken);
    }

    private async Task<Result<LlmCheckResult>> RunAsync(ResolvedModelTarget target, CancellationToken cancellationToken)
    {
        try
        {
            return await check.CheckAsync(target, cancellationToken);
        }
        catch (SsrfBlockedException)
        {
            return Result.Fail(JarvisErrors.SsrfBlocked);
        }
    }

    private static TimeSpan Timeout(int? seconds) =>
        TimeSpan.FromSeconds(seconds is >= HouseholdLlmSettings.MinTimeoutSeconds and <= HouseholdLlmSettings.MaxTimeoutSeconds ? seconds.Value : HouseholdLlmSettings.DefaultTimeoutSeconds);

    /// <summary>Address, model, timeout and key rules (2.9, 2.11); fields not given come from what is stored.</summary>
    private async Task<Result<Provider>> ProviderAsync(
        string? baseUrl, string? model, string? apiKey, int? timeoutSeconds,
        string? storedUrl, string? storedModel, int storedTimeout, string? storedKey, CancellationToken cancellationToken)
    {
        var url = (baseUrl ?? storedUrl)?.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0)
        {
            return Result.Fail(JarvisErrors.InvalidUrl);
        }

        var name = (model ?? storedModel)?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail(JarvisErrors.InvalidModel);
        }

        if (url!.Length > MaxUrlLength || name.Length > MaxModelLength || apiKey?.Trim().Length > MaxKeyLength)
        {
            return Result.Fail(JarvisErrors.TooLong);
        }

        var timeout = timeoutSeconds ?? storedTimeout;
        if (timeout is < HouseholdLlmSettings.MinTimeoutSeconds or > HouseholdLlmSettings.MaxTimeoutSeconds)
        {
            return Result.Fail(JarvisErrors.InvalidTimeout);
        }

        if (!await guard.AllowsWithDnsAsync(uri, SelfHosts(), await SelfIpsAsync(cancellationToken), cancellationToken))
        {
            return Result.Fail(JarvisErrors.SsrfBlocked);
        }

        string? plain = null;
        string? keep = null;
        if (apiKey is not null)
        {
            plain = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
            keep = plain is null ? null : Protector.Protect(plain);
        }
        else if (!string.IsNullOrEmpty(storedKey))
        {
            // The stored key must not travel to another host: a new origin needs the key typed again.
            if (!SameOrigin(storedUrl, uri))
            {
                return Result.Fail(JarvisErrors.KeyRequired);
            }

            keep = storedKey;
            plain = Unprotect(storedKey);
        }

        return new Provider(url, name, timeout, plain, keep);
    }

    private HashSet<string> SelfHosts() => DependencyInjection.SelfHosts(configuration);

    private async Task<IReadOnlySet<IPAddress>> SelfIpsAsync(CancellationToken cancellationToken)
    {
        var ips = new HashSet<IPAddress>();
        foreach (var host in SelfHosts())
        {
            try
            {
                ips.UnionWith((await Dns.GetHostAddressesAsync(host, cancellationToken)).Select(a => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a));
            }
            catch (SocketException)
            {
                // A name that does not resolve cannot be the way back in.
            }
        }

        return ips;
    }

    private async Task<Result> AdminGateAsync(Guid householdId, Guid userId, CancellationToken cancellationToken)
    {
        var role = await RoleAsync(householdId, userId, cancellationToken);
        if (role is null)
        {
            return Result.Fail(JarvisErrors.HouseholdNotFound);
        }

        if (role < HouseholdRole.Admin)
        {
            return Result.Fail(JarvisErrors.Forbidden);
        }

        return await store.AllowScopedModelsAsync(cancellationToken) ? Result.Ok() : Result.Fail(JarvisErrors.ScopedModelsDisabled);
    }

    private async Task<HouseholdRole?> RoleAsync(Guid householdId, Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            return await roles.GetRoleAsync(householdId, userId, cancellationToken);
        }
        catch (HouseholdRolesUnavailableException)
        {
            return null;
        }
    }

    private async Task<Result<Guid>> DesktopMemberAsync(Guid householdId, Guid? desktopUserId, CancellationToken cancellationToken) =>
        desktopUserId is { } id && await RoleAsync(householdId, id, cancellationToken) >= HouseholdRole.Member
            ? id
            : Result.Fail(JarvisErrors.DesktopMemberInvalid);

    private static Result<LlmMode> ParseMode(string? mode, bool household) => mode switch
    {
        "ServerDefault" => LlmMode.ServerDefault,
        "ExternalProvider" => LlmMode.ExternalProvider,
        "Desktop" => LlmMode.Desktop,
        "MemberDesktop" when household => LlmMode.Desktop,
        "MyDesktop" when !household => LlmMode.Desktop,
        _ => Result.Fail(JarvisErrors.InvalidMode),
    };

    private async Task<HouseholdLlmSettingsView> HouseholdViewAsync(HouseholdLlmSettings? row, Guid householdId, bool full, CancellationToken cancellationToken)
    {
        var allow = await store.AllowScopedModelsAsync(cancellationToken);
        var (effective, model) = ("Server", (string?)(await store.CurrentAsync(cancellationToken)).Model);
        if (allow && row is not null)
        {
            if (row is { Mode: LlmMode.ExternalProvider, BaseUrl: not null, Model: not null })
            {
                (effective, model) = ("Household", row.Model);
            }
            else if (row is { Mode: LlmMode.Desktop, ConsentStatus: DesktopConsentStatus.Approved, DesktopUserId: { } computer })
            {
                (effective, model) = ("HouseholdDesktop", presence.ModelName(computer));
            }
        }

        if (!full)
        {
            return new HouseholdLlmSettingsView(effective, model, allow);
        }

        if (row is null)
        {
            return new HouseholdLlmSettingsView(effective, model, allow, Mode: "ServerDefault");
        }

        string? name = null;
        if (row.DesktopUserId is { } user)
        {
            try
            {
                name = await roles.GetNameAsync(householdId, user, cancellationToken);
            }
            catch (HouseholdRolesUnavailableException)
            {
                // The name is a nicety: the view still answers.
            }
        }

        return new HouseholdLlmSettingsView(
            effective, model, allow, row.Mode == LlmMode.Desktop ? "MemberDesktop" : row.Mode.ToString(), row.BaseUrl, row.Model,
            !string.IsNullOrEmpty(row.ApiKeyProtected), row.TimeoutSeconds, row.OnlyHouseholdOrServer, row.DesktopUserId, name,
            row.ConsentStatus == DesktopConsentStatus.Approved && row.DesktopUserId is { } id && presence.IsConnected(id), row.ConsentStatus.ToString());
    }

    private async Task<AccountLlmSettingsView> AccountViewAsync(AccountLlmSettings? row, Guid userId, CancellationToken cancellationToken)
    {
        var allow = await store.AllowScopedModelsAsync(cancellationToken);
        return row is null
            ? new AccountLlmSettingsView("ServerDefault", null, null, false, HouseholdLlmSettings.DefaultTimeoutSeconds, allow, presence.IsConnected(userId), presence.ModelName(userId))
            : new AccountLlmSettingsView(
                row.Mode == LlmMode.Desktop ? "MyDesktop" : row.Mode.ToString(), row.BaseUrl, row.Model, !string.IsNullOrEmpty(row.ApiKeyProtected),
                row.TimeoutSeconds, allow, presence.IsConnected(userId), presence.ModelName(userId));
    }

    private IDataProtector Protector => dataProtection.CreateProtector(ModelChainResolver.KeyPurpose);

    private static bool SameOrigin(string? stored, Uri next) =>
        Uri.TryCreate(stored?.Trim(), UriKind.Absolute, out var old)
        && string.Equals(old.GetLeftPart(UriPartial.Authority), next.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

    private string? Unprotect(string value)
    {
        try
        {
            return Protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

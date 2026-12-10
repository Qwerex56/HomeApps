using System.Security.Cryptography;
using Jarvis.Domain.Settings;
using Jarvis.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jarvis.Infrastructure.Brain;

/// <summary>
/// The model connection (D14): the admin's settings from the database win, <c>Jarvis:OpenAi</c> from the environment
/// is the fallback. The key is protected with Data Protection and is never returned.
/// </summary>
public sealed class LlmSettingsStore(JarvisDbContext db, IDataProtectionProvider dataProtection, IOptions<OpenAiChatOptions> environment) : ILlmConnection
{
    public const int MaxTimeoutSeconds = 120;
    private const string Purpose = "Jarvis.LlmSettings.ApiKey";

    private IDataProtector Protector => dataProtection.CreateProtector(Purpose);

    public async Task<LlmSettingsView> GetAsync(CancellationToken cancellationToken)
    {
        var current = await CurrentAsync(cancellationToken);
        return new LlmSettingsView(current.BaseUrl, current.Model, !string.IsNullOrWhiteSpace(current.ApiKey), (int)current.Timeout.TotalSeconds, await AllowScopedModelsAsync(cancellationToken));
    }

    public async Task<OpenAiChatOptions> CurrentAsync(CancellationToken cancellationToken)
    {
        var env = environment.Value;
        var row = await db.LlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == JarvisLlmSettings.SingleId, cancellationToken);
        if (row is null)
        {
            return env;
        }

        // An empty column falls back to the environment, so flipping a switch on a fresh row never blanks the .env model.
        var ownUrl = !string.IsNullOrWhiteSpace(row.BaseUrl);
        return new OpenAiChatOptions
        {
            BaseUrl = ownUrl ? row.BaseUrl : env.BaseUrl,
            Model = string.IsNullOrWhiteSpace(row.Model) ? env.Model : row.Model,
            ApiKey = Unprotect(row.ApiKeyProtected) ?? (ownUrl ? null : env.ApiKey),
            Timeout = row.TimeoutSeconds > 0 ? TimeSpan.FromSeconds(row.TimeoutSeconds) : env.Timeout,
            MaxTurns = env.MaxTurns,
            GatewayUrl = env.GatewayUrl,
        };
    }

    public async Task<bool> AllowScopedModelsAsync(CancellationToken cancellationToken) =>
        await db.LlmSettings.AsNoTracking().Where(s => s.Id == JarvisLlmSettings.SingleId).Select(s => (bool?)s.AllowScopedModels).FirstOrDefaultAsync(cancellationToken) ?? true;

    /// <summary>The Owner's switch alone: needs no model URL in the database.</summary>
    public async Task SetAllowScopedModelsAsync(bool allow, CancellationToken cancellationToken)
    {
        var row = await db.LlmSettings.FirstOrDefaultAsync(s => s.Id == JarvisLlmSettings.SingleId, cancellationToken);
        if (row is null)
        {
            row = new JarvisLlmSettings();
            db.LlmSettings.Add(row);
        }

        row.SetAllowScopedModels(allow);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AutomationJarvisLimits> AutomationLimitsAsync(CancellationToken cancellationToken) =>
        (await db.LlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == JarvisLlmSettings.SingleId, cancellationToken))
            ?.AutomationLimits ?? AutomationJarvisLimits.Default;

    public async Task SaveAutomationLimitsAsync(AutomationJarvisLimits limits, CancellationToken cancellationToken)
    {
        var row = await db.LlmSettings.FirstOrDefaultAsync(s => s.Id == JarvisLlmSettings.SingleId, cancellationToken);
        if (row is null)
        {
            row = new JarvisLlmSettings();
            db.LlmSettings.Add(row);
        }

        row.SetAutomationLimits(limits);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary><paramref name="apiKey"/>: <c>null</c> keeps the stored key, an empty string removes it.</summary>
    public async Task SaveAsync(string baseUrl, string model, string? apiKey, int timeoutSeconds, CancellationToken cancellationToken)
    {
        var row = await db.LlmSettings.FirstOrDefaultAsync(s => s.Id == JarvisLlmSettings.SingleId, cancellationToken);
        if (row is null)
        {
            row = new JarvisLlmSettings();
            db.LlmSettings.Add(row);
        }

        var env = environment.Value;
        var firstOwnKey = string.IsNullOrWhiteSpace(row.BaseUrl) && string.IsNullOrEmpty(row.ApiKeyProtected);
        row.Set(baseUrl.Trim(), model.Trim(), timeoutSeconds);
        if (apiKey is not null)
        {
            row.SetApiKey(string.IsNullOrWhiteSpace(apiKey) ? null : Protector.Protect(apiKey.Trim()));
        }
        else if (firstOwnKey && !string.IsNullOrWhiteSpace(env.ApiKey) && SameOrigin(env.BaseUrl, baseUrl.Trim()))
        {
            // The first save keeps working with the .env key, but only toward the host it was meant for.
            row.SetApiKey(Protector.Protect(env.ApiKey));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool SameOrigin(string? stored, string next) =>
        Uri.TryCreate(stored?.Trim(), UriKind.Absolute, out var old) && Uri.TryCreate(next, UriKind.Absolute, out var other)
        && string.Equals(old.GetLeftPart(UriPartial.Authority), other.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

    private string? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            return Protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            // The keys were lost: as if there were no key, the admin sets it again.
            return null;
        }
    }
}

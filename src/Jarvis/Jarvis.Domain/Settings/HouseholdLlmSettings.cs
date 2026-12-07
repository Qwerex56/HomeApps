using FluentResults;

namespace Jarvis.Domain.Settings;

/// <summary>
/// The household's own model (jarvis-model-per-scope 2.7, 2.13): a provider with a protected key, or a member's computer
/// that works only after its owner consents. Absent row = the server's model.
/// </summary>
public sealed class HouseholdLlmSettings
{
    public const int MinTimeoutSeconds = 1;
    public const int MaxTimeoutSeconds = 120;
    public const int DefaultTimeoutSeconds = 10;

    private HouseholdLlmSettings() { }

    public Guid HouseholdId { get; private set; }

    public LlmMode Mode { get; private set; }

    /// <summary>2.6: when the household's model fails, skip the speaker's account model and go to the server's.</summary>
    public bool OnlyHouseholdOrServer { get; private set; }

    public string? BaseUrl { get; private set; }

    public string? Model { get; private set; }

    public string? ApiKeyProtected { get; private set; }

    public int TimeoutSeconds { get; private set; } = DefaultTimeoutSeconds;

    public Guid? DesktopUserId { get; private set; }

    public DesktopConsentStatus ConsentStatus { get; private set; }

    public Guid? ConsentRequestedBy { get; private set; }

    public DateTimeOffset? ConsentRequestedAt { get; private set; }

    public DateTimeOffset? ConsentDecidedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static HouseholdLlmSettings Create(Guid householdId, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (householdId == Guid.Empty)
        {
            throw new ArgumentException("A household is required.", nameof(householdId));
        }

        return new HouseholdLlmSettings { HouseholdId = householdId, Mode = LlmMode.ServerDefault, UpdatedAt = time.GetUtcNow() };
    }

    public Result UseServer(bool onlyHouseholdOrServer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        Mode = LlmMode.ServerDefault;
        OnlyHouseholdOrServer = onlyHouseholdOrServer;
        ClearProvider();
        ClearDesktop();
        UpdatedAt = time.GetUtcNow();
        return Result.Ok();
    }

    public Result UseProvider(string baseUrl, string model, int timeoutSeconds, bool onlyHouseholdOrServer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (timeoutSeconds is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            return Result.Fail(JarvisErrors.InvalidTimeout);
        }

        Mode = LlmMode.ExternalProvider;
        OnlyHouseholdOrServer = onlyHouseholdOrServer;
        BaseUrl = baseUrl;
        Model = model;
        TimeoutSeconds = timeoutSeconds;
        ClearDesktop();
        UpdatedAt = time.GetUtcNow();
        return Result.Ok();
    }

    public void SetApiKey(string? protectedKey) => ApiKeyProtected = protectedKey;

    /// <summary>Picks a member's computer; it is used only after <see cref="DecideDesktopConsent"/> approves.</summary>
    public Result RequestDesktopConsent(Guid desktopUserId, Guid requestedBy, bool onlyHouseholdOrServer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        var now = time.GetUtcNow();
        Mode = LlmMode.Desktop;
        OnlyHouseholdOrServer = onlyHouseholdOrServer;
        ClearProvider();
        DesktopUserId = desktopUserId;
        ConsentStatus = DesktopConsentStatus.Pending;
        ConsentRequestedBy = requestedBy;
        ConsentRequestedAt = now;
        ConsentDecidedAt = null;
        UpdatedAt = now;
        return Result.Ok();
    }

    public void SetOnlyHouseholdOrServer(bool value, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        OnlyHouseholdOrServer = value;
        UpdatedAt = time.GetUtcNow();
    }

    /// <summary>Only the computer's owner decides, and only a pending request.</summary>
    public Result DecideDesktopConsent(Guid userId, bool approve, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (Mode != LlmMode.Desktop || DesktopUserId != userId || ConsentStatus != DesktopConsentStatus.Pending)
        {
            return Result.Fail(JarvisErrors.ConsentNotFound);
        }

        ConsentStatus = approve ? DesktopConsentStatus.Approved : DesktopConsentStatus.Revoked;
        ConsentDecidedAt = time.GetUtcNow();
        UpdatedAt = ConsentDecidedAt.Value;
        return Result.Ok();
    }

    public Result RevokeDesktopConsent(Guid userId, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (Mode != LlmMode.Desktop || DesktopUserId != userId || ConsentStatus is not (DesktopConsentStatus.Pending or DesktopConsentStatus.Approved))
        {
            return Result.Fail(JarvisErrors.ConsentNotFound);
        }

        ConsentStatus = DesktopConsentStatus.Revoked;
        ConsentDecidedAt = time.GetUtcNow();
        UpdatedAt = ConsentDecidedAt.Value;
        return Result.Ok();
    }

    /// <summary>The computer's owner left, lost the role, or was disabled: the household's model is the server's again.</summary>
    public void ClearDesktopBinding(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        Mode = LlmMode.ServerDefault;
        ClearDesktop();
        UpdatedAt = time.GetUtcNow();
    }

    public bool UsesDesktopOf(Guid userId) => Mode == LlmMode.Desktop && DesktopUserId == userId;

    private void ClearProvider()
    {
        BaseUrl = null;
        Model = null;
        ApiKeyProtected = null;
        TimeoutSeconds = DefaultTimeoutSeconds;
    }

    private void ClearDesktop()
    {
        DesktopUserId = null;
        ConsentStatus = DesktopConsentStatus.None;
        ConsentRequestedBy = null;
        ConsentRequestedAt = null;
        ConsentDecidedAt = null;
    }
}

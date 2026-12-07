using FluentResults;

namespace Jarvis.Domain.Settings;

/// <summary>A person's own model (jarvis-model-per-scope 2.8): a provider with a protected key, or their own computer. Absent row = the server's model.</summary>
public sealed class AccountLlmSettings
{
    private AccountLlmSettings() { }

    public Guid UserId { get; private set; }

    public LlmMode Mode { get; private set; }

    public string? BaseUrl { get; private set; }

    public string? Model { get; private set; }

    public string? ApiKeyProtected { get; private set; }

    public int TimeoutSeconds { get; private set; } = HouseholdLlmSettings.DefaultTimeoutSeconds;

    public DateTimeOffset UpdatedAt { get; private set; }

    public static AccountLlmSettings Create(Guid userId, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A person is required.", nameof(userId));
        }

        return new AccountLlmSettings { UserId = userId, Mode = LlmMode.ServerDefault, UpdatedAt = time.GetUtcNow() };
    }

    public Result UseServer(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        Mode = LlmMode.ServerDefault;
        ClearProvider();
        UpdatedAt = time.GetUtcNow();
        return Result.Ok();
    }

    public Result UseDesktop(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        Mode = LlmMode.Desktop;
        ClearProvider();
        UpdatedAt = time.GetUtcNow();
        return Result.Ok();
    }

    public Result UseProvider(string baseUrl, string model, int timeoutSeconds, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        if (timeoutSeconds is < HouseholdLlmSettings.MinTimeoutSeconds or > HouseholdLlmSettings.MaxTimeoutSeconds)
        {
            return Result.Fail(JarvisErrors.InvalidTimeout);
        }

        Mode = LlmMode.ExternalProvider;
        BaseUrl = baseUrl;
        Model = model;
        TimeoutSeconds = timeoutSeconds;
        UpdatedAt = time.GetUtcNow();
        return Result.Ok();
    }

    public void SetApiKey(string? protectedKey) => ApiKeyProtected = protectedKey;

    private void ClearProvider()
    {
        BaseUrl = null;
        Model = null;
        ApiKeyProtected = null;
        TimeoutSeconds = HouseholdLlmSettings.DefaultTimeoutSeconds;
    }
}

namespace Jarvis.Domain.Settings;

/// <summary>
/// The model connection an admin sets in the web app (jarvis-desktop-rework D14): one row. The API key is stored only
/// protected (ASP.NET Data Protection) and never leaves the server.
/// </summary>
public sealed class JarvisLlmSettings
{
    public const int SingleId = 1;

    public int Id { get; private set; } = SingleId;

    public string BaseUrl { get; private set; } = string.Empty;

    public string Model { get; private set; } = string.Empty;

    public string? ApiKeyProtected { get; private set; }

    public int TimeoutSeconds { get; private set; }

    /// <summary>The server Owner's switch (jarvis-model-per-scope 2.10): off, and everybody uses the server's model.</summary>
    public bool AllowScopedModels { get; private set; } = true;

    public int AutomationHouseholdDailyLimit { get; private set; } = AutomationJarvisLimits.DefaultHouseholdDaily;

    public int AutomationAccountDailyLimit { get; private set; } = AutomationJarvisLimits.DefaultAccountDaily;

    public int AutomationTimeoutSeconds { get; private set; } = AutomationJarvisLimits.DefaultTimeoutSeconds;

    public decimal? DailyBudgetUsd { get; private set; }

    public AutomationJarvisLimits AutomationLimits =>
        new(AutomationHouseholdDailyLimit, AutomationAccountDailyLimit, AutomationTimeoutSeconds, DailyBudgetUsd);

    public void SetAutomationLimits(AutomationJarvisLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        AutomationHouseholdDailyLimit = limits.HouseholdDaily;
        AutomationAccountDailyLimit = limits.AccountDaily;
        AutomationTimeoutSeconds = limits.TimeoutSeconds;
        DailyBudgetUsd = limits.DailyBudgetUsd;
    }

    public void Set(string baseUrl, string model, int timeoutSeconds)
    {
        BaseUrl = baseUrl;
        Model = model;
        TimeoutSeconds = timeoutSeconds;
    }

    public void SetApiKey(string? protectedKey) => ApiKeyProtected = protectedKey;

    public void SetAllowScopedModels(bool allow) => AllowScopedModels = allow;
}

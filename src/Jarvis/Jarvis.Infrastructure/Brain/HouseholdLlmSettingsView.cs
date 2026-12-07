namespace Jarvis.Infrastructure.Brain;

/// <summary>
/// A household's model. Every member sees <see cref="EffectiveMode"/> (<c>Server</c>, <c>Household</c>, <c>HouseholdDesktop</c>),
/// <see cref="EffectiveModel"/> and <see cref="AllowScopedModels"/>; the rest is for its admins. The key never comes out.
/// </summary>
public sealed record HouseholdLlmSettingsView(
    string EffectiveMode,
    string? EffectiveModel,
    bool AllowScopedModels,
    string? Mode = null,
    string? BaseUrl = null,
    string? Model = null,
    bool ApiKeySet = false,
    int TimeoutSeconds = 10,
    bool OnlyHouseholdOrServer = false,
    Guid? DesktopUserId = null,
    string? DesktopUserDisplayName = null,
    bool DesktopConnected = false,
    string ConsentStatus = "None");

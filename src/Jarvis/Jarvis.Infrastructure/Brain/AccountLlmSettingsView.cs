namespace Jarvis.Infrastructure.Brain;

/// <summary>A person's own model; the key never comes out.</summary>
public sealed record AccountLlmSettingsView(
    string Mode, string? BaseUrl, string? Model, bool ApiKeySet, int TimeoutSeconds, bool AllowScopedModels, bool DesktopConnected, string? DesktopModelName);

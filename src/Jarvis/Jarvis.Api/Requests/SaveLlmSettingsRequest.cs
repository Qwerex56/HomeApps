namespace Jarvis.Api.Requests;

/// <param name="AllowScopedModels">The Owner's switch for households' and accounts' own models; absent leaves it.</param>
/// <param name="ApiKey">Absent keeps the stored key, an empty string removes it.</param>
internal sealed record SaveLlmSettingsRequest(string? BaseUrl, string? Model, string? ApiKey, int TimeoutSeconds, bool? AllowScopedModels = null);

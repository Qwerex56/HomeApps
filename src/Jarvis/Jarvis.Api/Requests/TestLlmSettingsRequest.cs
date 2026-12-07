namespace Jarvis.Api.Requests;

/// <summary>A draft to test; fields left out come from what is saved, and a missing key is reused toward the same origin.</summary>
internal sealed record TestLlmSettingsRequest(string? Mode, string? BaseUrl, string? Model, string? ApiKey, int? TimeoutSeconds, Guid? DesktopUserId);

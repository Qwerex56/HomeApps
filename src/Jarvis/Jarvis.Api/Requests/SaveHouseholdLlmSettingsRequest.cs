namespace Jarvis.Api.Requests;

/// <param name="Mode"><c>ServerDefault</c>, <c>ExternalProvider</c> or <c>MemberDesktop</c>.</param>
/// <param name="ApiKey">Absent keeps the stored key, an empty string removes it.</param>
internal sealed record SaveHouseholdLlmSettingsRequest(
    string Mode, string? BaseUrl, string? Model, string? ApiKey, int? TimeoutSeconds, bool OnlyHouseholdOrServer, Guid? DesktopUserId);

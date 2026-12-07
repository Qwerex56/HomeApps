namespace Jarvis.Infrastructure.Brain;

/// <summary>What a person typed for a household's or their own model. <c>null</c> fields keep what is stored (the key too).</summary>
/// <param name="Mode"><c>ServerDefault</c>, <c>ExternalProvider</c>, or <c>MemberDesktop</c> / <c>MyDesktop</c> (<c>Desktop</c>).</param>
/// <param name="ApiKey"><c>null</c> keeps the stored key (only toward the same origin), an empty string removes it.</param>
public sealed record ScopedLlmInput(
    string? Mode, string? BaseUrl, string? Model, string? ApiKey, int? TimeoutSeconds, bool OnlyHouseholdOrServer, Guid? DesktopUserId);

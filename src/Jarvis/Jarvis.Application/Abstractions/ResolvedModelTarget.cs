namespace Jarvis.Application.Abstractions;

/// <param name="ApiKey">In clear, for this call only; never logged or returned.</param>
/// <param name="Timeout">One model call; a link before the last one is cut to 10 s so a long chain does not keep the person waiting.</param>
/// <param name="DesktopUserId">Whose computer answers, for the desktop kinds.</param>
/// <param name="IsFinalHop">The server's model: nothing comes after it.</param>
public sealed record ResolvedModelTarget(
    ScopeKind Kind, string BaseUrl, string Model, string? ApiKey, TimeSpan Timeout, Guid? DesktopUserId, bool IsFinalHop);

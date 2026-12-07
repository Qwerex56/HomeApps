namespace Jarvis.Infrastructure.Brain;

/// <summary>A household's request to use the person's computer as its model (2.13).</summary>
public sealed record DesktopConsentView(
    Guid HouseholdId, string Status, Guid? RequestedBy, DateTimeOffset? RequestedAt, DateTimeOffset? DecidedAt, bool OnlyHouseholdOrServer);

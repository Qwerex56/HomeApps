namespace Auth.Domain.ConnectedApps;

/// <summary>
/// household-events 2.13: what the person allowed a connected app to receive from the event bus. Fixed for the life of
/// the session; changing it takes a new consent.
/// </summary>
public sealed record EventGrant(
    bool Read, bool Webhook, bool Location, bool Account, IReadOnlyList<Guid> HouseholdIds, string? WebhookHost)
{
    public const int MaxHouseholds = 50;
    public const int WebhookHostMaxLength = 255;

    public static EventGrant None { get; } = new(false, false, false, false, [], null);
}

namespace Jarvis.Application.Abstractions;

/// <summary>
/// household-events 2.13: what a connected app's session may receive, as the person consented (its token's claims).
/// It only narrows what the person themselves may see.
/// </summary>
public sealed record ExternalGrant(Guid SessionId, bool Location, bool Account, IReadOnlyList<Guid> HouseholdIds)
{
    public bool Allows(bool accountEvent, Guid? householdId, bool isLocation) =>
        (Location || !isLocation) && (accountEvent ? Account : householdId is { } id && HouseholdIds.Contains(id));
}

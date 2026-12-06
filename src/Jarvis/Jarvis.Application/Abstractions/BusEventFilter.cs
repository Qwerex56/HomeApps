namespace Jarvis.Application.Abstractions;

/// <summary>
/// What one person may read of the history: their account's events (<see cref="AccountUserId"/>, if asked for) and, per
/// household, as much as their role there allows. Guests never see location events.
/// </summary>
public sealed record BusEventFilter(
    Guid? AccountUserId,
    IReadOnlyList<Guid> GuestHouseholds,
    IReadOnlyList<Guid> MemberHouseholds,
    IReadOnlyList<Guid> AdminHouseholds,
    bool ExcludeLocation = false);

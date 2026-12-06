using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

internal sealed class FakeBusEventRepository : IBusEventRepository
{
    public List<BusEvent> Events { get; } = [];

    public void Add(BusEvent busEvent) => Events.Add(busEvent);

    public Task<bool> IsRecordedAsync(string source, Guid messageId, CancellationToken cancellationToken) =>
        Task.FromResult(Events.Any(e => e.Source == source && e.SourceMessageId == messageId));

    public Task<IReadOnlyList<BusEvent>> ListAsync(
        BusEventFilter filter, Guid? since, int limit, DateTimeOffset now, CancellationToken cancellationToken)
    {
        bool Allowed(BusEvent e) => e.Scope == EventScope.Account
            ? e.UserId == filter.AccountUserId
            : Sees(filter.GuestHouseholds, HouseholdRole.Guest, e) || Sees(filter.MemberHouseholds, HouseholdRole.Member, e)
                || Sees(filter.AdminHouseholds, HouseholdRole.Admin, e);
        var found = Events.Where(e => e.ExpiresAt > now && Allowed(e) && !(filter.ExcludeLocation && e.IsLocation) && (since is not { } last || e.Id.CompareTo(last) > 0))
            .OrderBy(e => e.Id).ToList();
        return Task.FromResult<IReadOnlyList<BusEvent>>(since is null ? [.. found.TakeLast(limit)] : [.. found.Take(limit)]);
    }

    private static bool Sees(IReadOnlyList<Guid> households, HouseholdRole role, BusEvent e) =>
        households.Contains(e.HouseholdId!.Value) && EventAudience.CanSee(role, e.Visibility, e.IsLocation);

    public Task<IReadOnlyList<Guid>> ListHouseholdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. Events.Where(e => e.HouseholdId != null).Select(e => e.HouseholdId!.Value).Distinct()]);

    public Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        Events.RemoveAll(e => e.ExpiresAt <= now);
        return Task.CompletedTask;
    }

    public Task DeleteHouseholdBeforeAsync(Guid householdId, DateTimeOffset before, CancellationToken cancellationToken)
    {
        Events.RemoveAll(e => e.HouseholdId == householdId && e.OccurredAt < before);
        return Task.CompletedTask;
    }

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        Events.RemoveAll(e => e.UserId == userId);
        return Task.CompletedTask;
    }
}

using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class BusEventRepository(JarvisDbContext db) : IBusEventRepository
{
    public void Add(BusEvent busEvent) => db.BusEvents.Add(busEvent);

    public Task<bool> IsRecordedAsync(string source, Guid messageId, CancellationToken cancellationToken) =>
        db.BusEvents.AnyAsync(e => e.SourceMessageId == messageId && e.Source == source, cancellationToken);

    public async Task<IReadOnlyList<BusEvent>> ListAsync(
        BusEventFilter filter, Guid? since, int limit, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var query = Visible(db.BusEvents.AsNoTracking(), filter, since, now);
        if (since is not null)
        {
            return await query.OrderBy(e => e.Id).Take(limit).ToListAsync(cancellationToken);
        }

        var newest = await query.OrderByDescending(e => e.Id).Take(limit).ToListAsync(cancellationToken);
        newest.Reverse();
        return newest;
    }

    /// <summary>The rule of <c>EventAudience</c> as a query. Ids are UUIDv7, so their order is the order of recording.</summary>
    internal static IQueryable<BusEvent> Visible(IQueryable<BusEvent> events, BusEventFilter filter, Guid? since, DateTimeOffset now)
    {
        var account = filter.AccountUserId;
        var guest = filter.GuestHouseholds.ToArray();
        var member = filter.MemberHouseholds.ToArray();
        var admin = filter.AdminHouseholds.ToArray();
        events = events.Where(e => e.ExpiresAt > now
            && ((e.Scope == EventScope.Account && account != null && e.UserId == account)
                || (e.Scope == EventScope.Household
                    && ((guest.Contains(e.HouseholdId!.Value) && e.Visibility == EventVisibility.Guest && !e.IsLocation)
                        || (member.Contains(e.HouseholdId!.Value) && (e.Visibility == EventVisibility.Guest || e.Visibility == EventVisibility.Member))
                        || (admin.Contains(e.HouseholdId!.Value) && e.Visibility != EventVisibility.OwnerOnly)))));
        if (filter.ExcludeLocation)
        {
            events = events.Where(e => !e.IsLocation);
        }

        if (since is { } last)
        {
            events = events.Where(e => EF.Functions.GreaterThan(ValueTuple.Create(e.Id), ValueTuple.Create(last)));
        }

        return events;
    }

    public async Task<IReadOnlyList<Guid>> ListHouseholdsAsync(CancellationToken cancellationToken) =>
        await db.BusEvents.Where(e => e.HouseholdId != null).Select(e => e.HouseholdId!.Value).Distinct().ToListAsync(cancellationToken);

    public Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.BusEvents.Where(e => e.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteHouseholdBeforeAsync(Guid householdId, DateTimeOffset before, CancellationToken cancellationToken) =>
        db.BusEvents.Where(e => e.HouseholdId == householdId && e.OccurredAt < before).ExecuteDeleteAsync(cancellationToken);

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken) =>
        db.BusEvents.Where(e => e.UserId == userId).ExecuteDeleteAsync(cancellationToken);
}

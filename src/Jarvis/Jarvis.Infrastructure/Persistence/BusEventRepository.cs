using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class BusEventRepository(JarvisDbContext db) : IBusEventRepository
{
    public void Add(BusEvent busEvent) => db.BusEvents.Add(busEvent);

    public Task<bool> IsRecordedAsync(string source, Guid messageId, CancellationToken cancellationToken) =>
        db.BusEvents.AnyAsync(e => e.SourceMessageId == messageId && e.Source == source, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListHouseholdsAsync(CancellationToken cancellationToken) =>
        await db.BusEvents.Where(e => e.HouseholdId != null).Select(e => e.HouseholdId!.Value).Distinct().ToListAsync(cancellationToken);

    public Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.BusEvents.Where(e => e.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteHouseholdBeforeAsync(Guid householdId, DateTimeOffset before, CancellationToken cancellationToken) =>
        db.BusEvents.Where(e => e.HouseholdId == householdId && e.OccurredAt < before).ExecuteDeleteAsync(cancellationToken);

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken) =>
        db.BusEvents.Where(e => e.UserId == userId).ExecuteDeleteAsync(cancellationToken);
}

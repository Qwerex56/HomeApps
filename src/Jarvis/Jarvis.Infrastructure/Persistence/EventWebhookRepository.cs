using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class EventWebhookRepository(JarvisDbContext db) : IEventWebhookRepository
{
    public void Add(EventWebhook webhook) => db.EventWebhooks.Add(webhook);

    public void Remove(EventWebhook webhook) => db.EventWebhooks.Remove(webhook);

    public Task<EventWebhook?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.EventWebhooks.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EventWebhook>> ListAsync(Guid userId, string? clientId, CancellationToken cancellationToken) =>
        await db.EventWebhooks.AsNoTracking()
            .Where(w => w.UserId == userId && (clientId == null || w.ClientId == clientId))
            .OrderBy(w => w.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventWebhook>> ListEnabledAsync(EventScope scope, Guid ownerId, CancellationToken cancellationToken) =>
        await db.EventWebhooks.AsNoTracking()
            .Where(w => w.Enabled && w.Scope == scope && (scope == EventScope.Account ? w.UserId == ownerId : w.HouseholdId == ownerId))
            .ToListAsync(cancellationToken);

    public Task DisableSessionAsync(Guid sessionId, CancellationToken cancellationToken) =>
        DisableAsync(db.EventWebhooks.Where(w => w.SessionId == sessionId), cancellationToken);

    public Task DisableUserAsync(Guid userId, Guid? householdId, CancellationToken cancellationToken) =>
        DisableAsync(db.EventWebhooks.Where(w => w.UserId == userId && (householdId == null || w.HouseholdId == householdId)), cancellationToken);

    public Task DisableHouseholdAsync(Guid householdId, CancellationToken cancellationToken) =>
        DisableAsync(db.EventWebhooks.Where(w => w.HouseholdId == householdId), cancellationToken);

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken) =>
        db.EventWebhooks.Where(w => w.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    private static Task<int> DisableAsync(IQueryable<EventWebhook> webhooks, CancellationToken cancellationToken) =>
        webhooks.ExecuteUpdateAsync(s => s.SetProperty(w => w.Enabled, false), cancellationToken);
}

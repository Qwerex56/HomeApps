using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class AutomationRepository(JarvisDbContext db) : IAutomationRepository
{
    public Task<Automation?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Automations.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Automation>> ListForHouseholdAsync(Guid householdId, CancellationToken cancellationToken) =>
        await db.Automations.Where(a => a.HouseholdId == householdId).OrderByDescending(a => a.CreatedAt).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Automation>> ListForAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Automations.Where(a => a.Scope == EventScope.Account && a.AuthorUserId == userId)
            .OrderByDescending(a => a.CreatedAt).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Automation>> ListInvolvingAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Automations.Where(a => a.AuthorUserId == userId || a.EffectiveUserId == userId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListEnabledIdsAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken)
    {
        var enabled = db.Automations.AsNoTracking().Where(a => a.Enabled);
        enabled = householdId is { } household
            ? enabled.Where(a => a.HouseholdId == household)
            : enabled.Where(a => a.Scope == EventScope.Account && a.AuthorUserId == userId);
        return await enabled.Select(a => a.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Automation>> ListDueScheduledAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Automations.AsNoTracking().Where(a => a.Enabled && a.NextRunAt != null && a.NextRunAt <= now).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Automation>> ListByNameAsync(string name, CancellationToken cancellationToken)
    {
        var pattern = name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        return await db.Automations.AsNoTracking().Where(a => EF.Functions.ILike(a.Name, pattern, "\\")).ToListAsync(cancellationToken);
    }

    public Task<bool> HasRunAsync(Guid automationId, Guid triggerEventId, CancellationToken cancellationToken) =>
        db.AutomationRuns.AnyAsync(r => r.AutomationId == automationId && r.TriggerEventId == triggerEventId, cancellationToken);

    public async Task<IReadOnlyList<AutomationRun>> ListRunsAsync(Guid automationId, int limit, CancellationToken cancellationToken) =>
        await db.AutomationRuns.AsNoTracking().Where(r => r.AutomationId == automationId)
            .OrderByDescending(r => r.StartedAt).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Automation>> ListByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.Automations.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AutomationRun>> ListRunsByIdAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken) =>
        runIds.Count == 0
            ? []
            : await db.AutomationRuns.AsNoTracking().Where(r => runIds.Contains(r.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AutomationRun>> ListLastRunsAsync(IReadOnlyCollection<Guid> automationIds, CancellationToken cancellationToken) =>
        automationIds.Count == 0
            ? []
            : await db.AutomationRuns.AsNoTracking()
                .Where(r => automationIds.Contains(r.AutomationId)
                    && !db.AutomationRuns.Any(n => n.AutomationId == r.AutomationId && n.StartedAt > r.StartedAt))
                .ToListAsync(cancellationToken);

    public Task<AccountTimeZone?> FindTimeZoneAsync(Guid userId, CancellationToken cancellationToken) =>
        db.AccountTimeZones.FirstOrDefaultAsync(z => z.UserId == userId, cancellationToken);

    public void AddTimeZone(AccountTimeZone timeZone) => db.AccountTimeZones.Add(timeZone);

    public Task ForgetTimeZoneAsync(Guid userId, CancellationToken cancellationToken) =>
        db.AccountTimeZones.Where(z => z.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    public async Task ForgetRunsOfUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.AutomationRuns.Where(r => r.TriggeredByUserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.TriggeredByUserId, (Guid?)null), cancellationToken);
        await db.JarvisAutomationUsages.Where(u => u.Scope == EventScope.Account && u.ScopeId == userId).ExecuteDeleteAsync(cancellationToken);
    }

    public void Add(Automation automation) => db.Automations.Add(automation);

    public void AddRun(AutomationRun run) => db.AutomationRuns.Add(run);

    public void Remove(Automation automation) => db.Automations.Remove(automation);

    public Task DeleteExcessRunsAsync(DateTimeOffset before, int keep, CancellationToken cancellationToken) =>
        db.AutomationRuns
            .Where(r => r.StartedAt < before
                && db.AutomationRuns.Count(n => n.AutomationId == r.AutomationId
                    && (n.StartedAt > r.StartedAt || (n.StartedAt == r.StartedAt && n.Id.CompareTo(r.Id) > 0))) >= keep)
            .ExecuteDeleteAsync(cancellationToken);
}

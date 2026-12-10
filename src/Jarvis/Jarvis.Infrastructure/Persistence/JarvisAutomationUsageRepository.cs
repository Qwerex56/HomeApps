using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;
using Jarvis.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class JarvisAutomationUsageRepository(JarvisDbContext db) : IAutomationJarvisUsageRepository
{
    public async Task<AutomationJarvisLimits> LimitsAsync(CancellationToken cancellationToken) =>
        (await db.LlmSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == JarvisLlmSettings.SingleId, cancellationToken))
            ?.AutomationLimits ?? AutomationJarvisLimits.Default;

    public async Task<bool> TryUseAsync(EventScope scope, Guid scopeId, DateOnly day, int limit, CancellationToken cancellationToken) =>
        limit > 0 && await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "JarvisAutomationUsages" AS u ("Scope", "ScopeId", "DateUtc", "Count", "EstimatedCostUsd")
            VALUES ({scope.ToString()}, {scopeId}, {day}, 1, 0)
            ON CONFLICT ("Scope", "ScopeId", "DateUtc") DO UPDATE SET "Count" = u."Count" + 1 WHERE u."Count" < {limit}
            """,
            cancellationToken) > 0;

    public async Task<bool> IsUsedUpAsync(EventScope scope, Guid scopeId, DateOnly day, int limit, CancellationToken cancellationToken) =>
        limit <= 0 || await db.JarvisAutomationUsages.AnyAsync(
            u => u.Scope == scope && u.ScopeId == scopeId && u.DateUtc == day && u.Count >= limit, cancellationToken);

    public Task AddCostAsync(EventScope scope, Guid scopeId, DateOnly day, decimal costUsd, CancellationToken cancellationToken) =>
        db.JarvisAutomationUsages.Where(u => u.Scope == scope && u.ScopeId == scopeId && u.DateUtc == day)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.EstimatedCostUsd, u => u.EstimatedCostUsd + costUsd), cancellationToken);
}

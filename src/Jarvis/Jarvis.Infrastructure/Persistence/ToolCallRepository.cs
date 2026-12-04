using Jarvis.Application.Abstractions;
using Jarvis.Domain.ToolCalls;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class ToolCallRepository(JarvisDbContext db) : IToolCallRepository
{
    public Task<ToolCall?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.ToolCalls.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ToolCall>> ListForRunAsync(Guid runId, CancellationToken cancellationToken) =>
        await db.ToolCalls.Where(c => c.RunId == runId).OrderBy(c => c.CalledAt).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ToolCall>> ListForRunsAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken) =>
        runIds.Count == 0
            ? []
            : await db.ToolCalls.Where(c => c.RunId != null && runIds.Contains(c.RunId.Value)).OrderBy(c => c.CalledAt).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ToolCall>> ListPendingForUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.ToolCalls
            .Where(c => c.UserId == userId && c.Status == ToolCallStatus.NeedsConfirmation && c.ConfirmBy > DateTimeOffset.UtcNow)
            .OrderByDescending(c => c.CalledAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ToolCall>> ListLogAsync(
        Guid userId, Guid? householdId, bool automations, int limit, CancellationToken cancellationToken)
    {
        var calls = db.ToolCalls.AsNoTracking();
        calls = householdId is not { } household ? calls.Where(c => c.UserId == userId)
            : automations ? calls.Where(c => c.HouseholdId == household && (c.AutomationId != null || c.UserId == userId))
            : calls.Where(c => c.HouseholdId == household && c.UserId == userId);
        return await calls.OrderByDescending(c => c.CalledAt).Take(limit).ToListAsync(cancellationToken);
    }

    public void Add(ToolCall toolCall) => db.ToolCalls.Add(toolCall);
}

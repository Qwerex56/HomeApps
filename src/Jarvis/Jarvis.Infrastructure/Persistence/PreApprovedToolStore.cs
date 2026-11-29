using Jarvis.Application.Abstractions;
using Jarvis.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Infrastructure.Persistence;

/// <summary>Only a "yes" is cached (the gateway asks on every call); every change drops the entry.</summary>
internal sealed class PreApprovedToolStore(JarvisDbContext db, IMemoryCache cache, TimeProvider time) : IPreApprovedToolStore
{
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(5);

    public async Task<bool> IsPreApprovedAsync(Guid userId, string toolName, CancellationToken cancellationToken)
    {
        var key = Key(userId, toolName);
        if (cache.TryGetValue(key, out bool known) && known)
        {
            return true;
        }

        var exists = await db.PreApprovedTools.AnyAsync(x => x.UserId == userId && x.ToolName == toolName, cancellationToken);
        if (exists)
        {
            cache.Set(key, true, Kept);
        }

        return exists;
    }

    public async Task<IReadOnlyList<UserPreApprovedTool>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.PreApprovedTools.AsNoTracking().Where(x => x.UserId == userId).OrderBy(x => x.ToolName).ToListAsync(cancellationToken);

    public async Task AddAsync(Guid userId, string toolName, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "UserPreApprovedTools" ("UserId", "ToolName", "CreatedAt") VALUES ({userId}, {toolName}, {now}) ON CONFLICT ("UserId", "ToolName") DO NOTHING""",
            cancellationToken);

        cache.Remove(Key(userId, toolName));
    }

    public async Task RemoveAsync(Guid userId, string toolName, CancellationToken cancellationToken)
    {
        await db.PreApprovedTools.Where(x => x.UserId == userId && x.ToolName == toolName).ExecuteDeleteAsync(cancellationToken);
        cache.Remove(Key(userId, toolName));
    }

    public async Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var names = await db.PreApprovedTools.Where(x => x.UserId == userId).Select(x => x.ToolName).ToListAsync(cancellationToken);
        await db.PreApprovedTools.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        foreach (var name in names)
        {
            cache.Remove(Key(userId, name));
        }
    }

    private static string Key(Guid userId, string toolName) => $"preapproved_{userId}_{toolName}";
}

using Jarvis.Application.Abstractions;
using Jarvis.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace Jarvis.Infrastructure.Persistence;

internal sealed class ScopedModelCleanup(JarvisDbContext db, IDesktopPresence presence, IHouseholdRoles roles, TimeProvider time) : IScopedModelCleanup
{
    public async Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.AccountLlmSettings.Where(s => s.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await ReleaseDesktopAsync(null, userId, cancellationToken);
        presence.Evict(userId);
    }

    public async Task ReleaseDesktopAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken)
    {
        var rows = await db.HouseholdLlmSettings
            .Where(s => s.Mode == LlmMode.Desktop && (householdId == null || s.HouseholdId == householdId) && (userId == null || s.DesktopUserId == userId))
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            row.ClearDesktopBinding(time);
        }

        if (rows.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        if (householdId is { } household)
        {
            roles.Forget(household);
        }
    }
}

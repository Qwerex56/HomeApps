using Households.Application.Abstractions;
using Households.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace Households.Infrastructure.Persistence;

internal sealed class ServerSettingsRepository(HouseholdsDbContext db) : IServerSettingsRepository
{
    public Task<HouseholdsServerSettings?> FindAsync(CancellationToken cancellationToken) =>
        db.ServerSettings.FirstOrDefaultAsync(s => s.Key == HouseholdsServerSettings.DefaultKey, cancellationToken);

    public void Add(HouseholdsServerSettings settings) => db.ServerSettings.Add(settings);
}

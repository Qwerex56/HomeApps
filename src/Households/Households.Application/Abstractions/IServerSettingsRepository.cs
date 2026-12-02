using Households.Domain.Settings;

namespace Households.Application.Abstractions;

public interface IServerSettingsRepository
{
    /// <summary>The one row, or <c>null</c> while the Owner has changed nothing.</summary>
    Task<HouseholdsServerSettings?> FindAsync(CancellationToken cancellationToken);

    void Add(HouseholdsServerSettings settings);
}

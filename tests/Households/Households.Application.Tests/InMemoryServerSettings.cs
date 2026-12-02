using Households.Application.Abstractions;
using Households.Domain.Settings;

namespace Households.Application.Tests;

internal sealed class InMemoryServerSettings : IServerSettingsRepository
{
    public HouseholdsServerSettings? Stored { get; private set; }

    public Task<HouseholdsServerSettings?> FindAsync(CancellationToken cancellationToken) => Task.FromResult(Stored);

    public void Add(HouseholdsServerSettings settings) => Stored = settings;
}

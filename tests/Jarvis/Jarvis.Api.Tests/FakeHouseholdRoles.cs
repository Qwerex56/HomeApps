using System.Collections.Concurrent;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Tests;

/// <summary>Households' members without Households: nobody is in a household unless a test says so.</summary>
internal sealed class FakeHouseholdRoles : IHouseholdRoles
{
    public ConcurrentDictionary<(Guid Household, Guid User), HouseholdRole> Set { get; } = new();

    public bool Down { get; set; }

    public Task<HouseholdRole?> GetRoleAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) => Down
        ? throw new HouseholdRolesUnavailableException()
        : Task.FromResult(Set.TryGetValue((householdId, userId), out var role) ? role : (HouseholdRole?)null);

    public void Forget(Guid householdId)
    {
    }
}

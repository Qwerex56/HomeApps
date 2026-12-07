using System.Collections.Concurrent;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Tests;

/// <summary>Households' members without Households: nobody is in a household unless a test says so.</summary>
internal sealed class FakeHouseholdRoles : IHouseholdRoles
{
    public ConcurrentDictionary<(Guid Household, Guid User), HouseholdRole> Set { get; } = new();

    public bool Down { get; set; }

    public bool NameDown { get; set; }

    public Task<HouseholdRole?> GetRoleAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) => Down
        ? throw new HouseholdRolesUnavailableException()
        : Task.FromResult(Set.TryGetValue((householdId, userId), out var role) ? role : (HouseholdRole?)null);

    public Task<IReadOnlyList<Guid>> ListAdminsAsync(Guid householdId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. Set.Where(m => m.Key.Household == householdId && m.Value >= HouseholdRole.Admin).Select(m => m.Key.User)]);

    public Task<string?> GetNameAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(Set.ContainsKey((householdId, userId)) ? "Ala" : null);

    public Task<string?> GetHouseholdNameAsync(Guid householdId, CancellationToken cancellationToken) => Down || NameDown
        ? throw new HouseholdRolesUnavailableException()
        : Task.FromResult<string?>("Dom Kowalskich");

    public void Forget(Guid householdId)
    {
    }
}

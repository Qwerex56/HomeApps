using HomeApps.Contracts.Households;

namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.3: who is in a household right now, so an event reaches only those who may see it.</summary>
public interface IHouseholdRoles
{
    /// <summary>The person's role, or <c>null</c> for someone without access (also in an unknown or archived household).</summary>
    /// <exception cref="HouseholdRolesUnavailableException">Households did not answer.</exception>
    Task<HouseholdRole?> GetRoleAsync(Guid householdId, Guid userId, CancellationToken cancellationToken);

    /// <summary>The household's admins and owner, to be told about its automations; empty when nobody can be named.</summary>
    /// <exception cref="HouseholdRolesUnavailableException">Households did not answer.</exception>
    Task<IReadOnlyList<Guid>> ListAdminsAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>How the household names the person, or <c>null</c> when it cannot tell.</summary>
    /// <exception cref="HouseholdRolesUnavailableException">Households did not answer.</exception>
    Task<string?> GetNameAsync(Guid householdId, Guid userId, CancellationToken cancellationToken);

    /// <summary>The household's own name, or <c>null</c> when it is unknown or archived.</summary>
    /// <exception cref="HouseholdRolesUnavailableException">Households did not answer.</exception>
    Task<string?> GetHouseholdNameAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>Something about the household's people changed: what is cached about it goes.</summary>
    void Forget(Guid householdId);
}

using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Abstractions;

/// <summary>automations 2.27: the remembered shapes of tools' answers, of a household or of an account.</summary>
public interface ICatalogSampleRepository
{
    /// <param name="ownerId">The household, or the person for the account scope.</param>
    Task<IReadOnlyList<CatalogSample>> ListAsync(EventScope scope, Guid ownerId, CancellationToken cancellationToken);

    Task<CatalogSample?> FindAsync(EventScope scope, Guid ownerId, string toolName, CancellationToken cancellationToken);

    /// <summary>Stores the sample over the one of the same tool and owner, also when two arrive at once.</summary>
    Task UpsertAsync(CatalogSample sample, CancellationToken cancellationToken);

    Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken);
}

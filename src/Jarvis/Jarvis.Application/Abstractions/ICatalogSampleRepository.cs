using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Abstractions;

/// <summary>automations 2.27: the remembered shapes of tools' answers, of a household or of an account.</summary>
public interface ICatalogSampleRepository
{
    /// <param name="ownerId">The household, or the person for the account scope.</param>
    Task<IReadOnlyList<CatalogSample>> ListAsync(EventScope scope, Guid ownerId, CancellationToken cancellationToken);

    Task<CatalogSample?> FindAsync(EventScope scope, Guid ownerId, string toolName, CancellationToken cancellationToken);

    void Add(CatalogSample sample);

    Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken);
}

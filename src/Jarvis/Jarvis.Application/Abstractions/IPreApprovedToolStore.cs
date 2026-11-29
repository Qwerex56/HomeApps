using Jarvis.Domain.Settings;

namespace Jarvis.Application.Abstractions;

/// <summary>The tools a person let JARVIS run without asking (spec 2.13). Saves at once: it is a decision, not part of a unit of work.</summary>
public interface IPreApprovedToolStore
{
    Task<bool> IsPreApprovedAsync(Guid userId, string toolName, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserPreApprovedTool>> ListAsync(Guid userId, CancellationToken cancellationToken);

    Task AddAsync(Guid userId, string toolName, CancellationToken cancellationToken);

    Task RemoveAsync(Guid userId, string toolName, CancellationToken cancellationToken);

    Task ForgetAsync(Guid userId, CancellationToken cancellationToken);
}

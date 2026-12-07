namespace Jarvis.Application.Abstractions;

/// <summary>
/// jarvis-model-per-scope 2.1-2.6, 2.10, 2.13: the models that may answer, in order. A private talk: account, server. A
/// household talk: household, account of the speaker (unless the household forbids it), server. The server's model is
/// always last; with the Owner's switch off it is the only one.
/// </summary>
public interface IModelChainResolver
{
    /// <param name="householdId">The household of the talk, or <c>null</c> for a private one.</param>
    /// <param name="anonymousSatellite">A satellite with nobody recognised: the household's model and the server's, never a person's.</param>
    Task<IReadOnlyList<ResolvedModelTarget>> ResolveAsync(Guid userId, Guid? householdId, bool anonymousSatellite, CancellationToken cancellationToken);
}

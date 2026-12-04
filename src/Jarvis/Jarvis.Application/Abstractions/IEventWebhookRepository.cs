using Jarvis.Domain.Events;

namespace Jarvis.Application.Abstractions;

public interface IEventWebhookRepository
{
    void Add(EventWebhook webhook);

    void Remove(EventWebhook webhook);

    Task<EventWebhook?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The person's webhooks, of one app when <paramref name="clientId"/> is given, oldest first.</summary>
    Task<IReadOnlyList<EventWebhook>> ListAsync(Guid userId, string? clientId, CancellationToken cancellationToken);

    /// <summary>The enabled webhooks of a household, or of an account.</summary>
    Task<IReadOnlyList<EventWebhook>> ListEnabledAsync(EventScope scope, Guid ownerId, CancellationToken cancellationToken);

    /// <summary>In the database at once.</summary>
    Task DisableSessionAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>In the database at once: the person's webhooks, of one household when given.</summary>
    Task DisableUserAsync(Guid userId, Guid? householdId, CancellationToken cancellationToken);

    /// <summary>In the database at once.</summary>
    Task DisableHouseholdAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>"Forget me", in the database at once.</summary>
    Task ForgetAsync(Guid userId, CancellationToken cancellationToken);
}

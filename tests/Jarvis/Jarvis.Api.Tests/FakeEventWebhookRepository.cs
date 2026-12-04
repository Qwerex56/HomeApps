using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

internal sealed class FakeEventWebhookRepository : IEventWebhookRepository
{
    public List<EventWebhook> Webhooks { get; } = [];

    public void Add(EventWebhook webhook) => Webhooks.Add(webhook);

    public void Remove(EventWebhook webhook) => Webhooks.Remove(webhook);

    public Task<EventWebhook?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Webhooks.FirstOrDefault(w => w.Id == id));

    public Task<IReadOnlyList<EventWebhook>> ListAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EventWebhook>>([.. Webhooks.Where(w => w.UserId == userId && w.SessionId == sessionId)]);

    public Task<IReadOnlyList<EventWebhook>> ListEnabledAsync(EventScope scope, Guid ownerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EventWebhook>>(
            [.. Webhooks.Where(w => w.Enabled && w.Scope == scope && (scope == EventScope.Account ? w.UserId == ownerId : w.HouseholdId == ownerId))]);

    public List<Guid> DisabledSessions { get; } = [];

    public Task DisableSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        DisabledSessions.Add(sessionId);
        return Task.CompletedTask;
    }

    public Task DisableUserAsync(Guid userId, Guid? householdId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task DisableHouseholdAsync(Guid householdId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        Webhooks.RemoveAll(w => w.UserId == userId);
        return Task.CompletedTask;
    }
}

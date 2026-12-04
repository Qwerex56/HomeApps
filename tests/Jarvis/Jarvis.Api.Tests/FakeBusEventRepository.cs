using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

internal sealed class FakeBusEventRepository : IBusEventRepository
{
    public List<BusEvent> Events { get; } = [];

    public void Add(BusEvent busEvent) => Events.Add(busEvent);

    public Task<bool> IsRecordedAsync(string source, Guid messageId, CancellationToken cancellationToken) =>
        Task.FromResult(Events.Any(e => e.Source == source && e.SourceMessageId == messageId));

    public Task<IReadOnlyList<Guid>> ListHouseholdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. Events.Where(e => e.HouseholdId != null).Select(e => e.HouseholdId!.Value).Distinct()]);

    public Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        Events.RemoveAll(e => e.ExpiresAt <= now);
        return Task.CompletedTask;
    }

    public Task DeleteHouseholdBeforeAsync(Guid householdId, DateTimeOffset before, CancellationToken cancellationToken)
    {
        Events.RemoveAll(e => e.HouseholdId == householdId && e.OccurredAt < before);
        return Task.CompletedTask;
    }

    public Task ForgetAsync(Guid userId, CancellationToken cancellationToken)
    {
        Events.RemoveAll(e => e.UserId == userId);
        return Task.CompletedTask;
    }
}

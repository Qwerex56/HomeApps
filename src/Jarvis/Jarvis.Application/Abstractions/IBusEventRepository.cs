using Jarvis.Domain.Events;

namespace Jarvis.Application.Abstractions;

public interface IBusEventRepository
{
    void Add(BusEvent busEvent);

    /// <summary>Whether this message of the source is already in the history.</summary>
    Task<bool> IsRecordedAsync(string source, Guid messageId, CancellationToken cancellationToken);

    /// <summary>The households that have history.</summary>
    Task<IReadOnlyList<Guid>> ListHouseholdsAsync(CancellationToken cancellationToken);

    /// <summary>In the database at once: everything whose <see cref="BusEvent.ExpiresAt"/> has passed.</summary>
    Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>In the database at once: the household's events that happened before <paramref name="before"/>.</summary>
    Task DeleteHouseholdBeforeAsync(Guid householdId, DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>"Forget me": the person's account events and the household events about them.</summary>
    Task ForgetAsync(Guid userId, CancellationToken cancellationToken);
}

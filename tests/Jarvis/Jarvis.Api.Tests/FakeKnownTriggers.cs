using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Tests;

internal sealed class FakeKnownTriggers : IKnownTriggers
{
    public List<KnownTrigger> Known { get; } = [];

    public Task<IReadOnlyList<KnownTrigger>> ListAsync(Guid? householdId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<KnownTrigger>>(Known);
}

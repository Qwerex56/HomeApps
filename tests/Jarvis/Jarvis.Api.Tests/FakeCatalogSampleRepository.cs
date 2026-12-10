using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

internal sealed class FakeCatalogSampleRepository : ICatalogSampleRepository
{
    public List<CatalogSample> Samples { get; } = [];

    public Task<IReadOnlyList<CatalogSample>> ListAsync(EventScope scope, Guid ownerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CatalogSample>>([.. Samples.Where(s => s.Scope == scope && s.HouseholdId == ownerId)]);

    public Task<CatalogSample?> FindAsync(EventScope scope, Guid ownerId, string toolName, CancellationToken cancellationToken) =>
        Task.FromResult(Samples.FirstOrDefault(s => s.Scope == scope && s.HouseholdId == ownerId && s.ToolName == toolName));

    public Task UpsertAsync(CatalogSample sample, CancellationToken cancellationToken)
    {
        Samples.RemoveAll(s => s.Scope == sample.Scope && s.HouseholdId == sample.HouseholdId && s.ToolName == sample.ToolName);
        Samples.Add(sample);
        return Task.CompletedTask;
    }

    public Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        Samples.RemoveAll(s => s.Scope == EventScope.Account && s.HouseholdId == userId);
        return Task.CompletedTask;
    }
}

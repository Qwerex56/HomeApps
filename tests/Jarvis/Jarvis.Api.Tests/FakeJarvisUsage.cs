using Jarvis.Application.Abstractions;
using Jarvis.Domain.Events;
using Jarvis.Domain.Settings;

namespace Jarvis.Api.Tests;

internal sealed class FakeJarvisUsage : IAutomationJarvisUsageRepository
{
    public AutomationJarvisLimits Limits { get; set; } = AutomationJarvisLimits.Default;

    public Dictionary<(EventScope, Guid, DateOnly), int> Used { get; } = [];

    public decimal Cost { get; private set; }

    public Task<AutomationJarvisLimits> LimitsAsync(CancellationToken cancellationToken) => Task.FromResult(Limits);

    public Task<bool> TryUseAsync(EventScope scope, Guid scopeId, DateOnly day, int limit, CancellationToken cancellationToken)
    {
        var used = Used.GetValueOrDefault((scope, scopeId, day));
        if (used >= limit)
        {
            return Task.FromResult(false);
        }

        Used[(scope, scopeId, day)] = used + 1;
        return Task.FromResult(true);
    }

    public Task<bool> IsUsedUpAsync(EventScope scope, Guid scopeId, DateOnly day, int limit, CancellationToken cancellationToken) =>
        Task.FromResult(Used.GetValueOrDefault((scope, scopeId, day)) >= limit);

    public Task AddCostAsync(EventScope scope, Guid scopeId, DateOnly day, decimal costUsd, CancellationToken cancellationToken)
    {
        Cost += costUsd;
        return Task.CompletedTask;
    }
}

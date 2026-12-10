using Jarvis.Domain.Events;
using Jarvis.Domain.Settings;

namespace Jarvis.Application.Abstractions;

/// <summary>automations 2.18: the limits of "Ask Jarvis" blocks and what was used of them today.</summary>
public interface IAutomationJarvisUsageRepository
{
    Task<AutomationJarvisLimits> LimitsAsync(CancellationToken cancellationToken);

    /// <summary>Counts one call, at once and for good; <c>false</c> when the day's limit is used up.</summary>
    Task<bool> TryUseAsync(EventScope scope, Guid scopeId, DateOnly day, int limit, CancellationToken cancellationToken);

    Task<bool> IsUsedUpAsync(EventScope scope, Guid scopeId, DateOnly day, int limit, CancellationToken cancellationToken);

    Task AddCostAsync(EventScope scope, Guid scopeId, DateOnly day, decimal costUsd, CancellationToken cancellationToken);
}

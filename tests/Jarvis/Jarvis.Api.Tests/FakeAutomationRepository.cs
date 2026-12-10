using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

internal sealed class FakeAutomationRepository : IAutomationRepository
{
    public List<Automation> Items { get; } = [];

    public List<AutomationRun> Runs { get; } = [];

    public List<AccountTimeZone> Zones { get; } = [];

    public Task<AccountTimeZone?> FindTimeZoneAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Zones.FirstOrDefault(z => z.UserId == userId));

    public void AddTimeZone(AccountTimeZone timeZone) => Zones.Add(timeZone);

    public Task ForgetRunsOfUserAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ForgetTimeZoneAsync(Guid userId, CancellationToken cancellationToken)
    {
        Zones.RemoveAll(z => z.UserId == userId);
        return Task.CompletedTask;
    }

    public Task<Automation?> FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Items.FirstOrDefault(a => a.Id == id));

    public Task<IReadOnlyList<Automation>> ListByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Automation>>([.. Items.Where(a => ids.Contains(a.Id))]);

    public Task<IReadOnlyList<Automation>> ListForHouseholdAsync(Guid householdId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Automation>>([.. Items.Where(a => a.HouseholdId == householdId)]);

    public Task<IReadOnlyList<Automation>> ListForAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Automation>>([.. Items.Where(a => a.Scope == EventScope.Account && a.AuthorUserId == userId)]);

    public Task<IReadOnlyList<Automation>> ListInvolvingAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Automation>>([.. Items.Where(a => a.AuthorUserId == userId || a.EffectiveUserId == userId)]);

    public Task<IReadOnlyList<Guid>> ListEnabledIdsAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. Items.Where(a => a.Enabled && a.HouseholdId == householdId && (householdId is not null || a.AuthorUserId == userId)).Select(a => a.Id)]);

    public Task<IReadOnlyList<Automation>> ListDueScheduledAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Automation>>([.. Items.Where(a => a.Enabled && a.NextRunAt <= now)]);

    public Task<IReadOnlyList<Automation>> ListByNameAsync(string name, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Automation>>([.. Items.Where(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))]);

    public Task<bool> HasRunAsync(Guid automationId, Guid triggerEventId, CancellationToken cancellationToken) =>
        Task.FromResult(Runs.Any(r => r.AutomationId == automationId && r.TriggerEventId == triggerEventId));

    public Task<IReadOnlyList<AutomationRun>> ListRunsAsync(Guid automationId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AutomationRun>>([.. Runs.Where(r => r.AutomationId == automationId).Take(limit)]);

    public Task<IReadOnlyList<AutomationRun>> ListRunsByIdAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AutomationRun>>([.. Runs.Where(r => runIds.Contains(r.Id))]);

    public Task<IReadOnlyList<AutomationRun>> ListLastRunsAsync(IReadOnlyCollection<Guid> automationIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AutomationRun>>([]);

    public void Add(Automation automation) => Items.Add(automation);

    public void AddRun(AutomationRun run) => Runs.Add(run);

    public void Remove(Automation automation) => Items.Remove(automation);

    public Task DeleteExcessRunsAsync(DateTimeOffset before, int keep, CancellationToken cancellationToken) => Task.CompletedTask;
}

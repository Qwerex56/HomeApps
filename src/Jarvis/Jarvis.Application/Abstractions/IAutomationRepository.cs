using Jarvis.Domain.Automations;

namespace Jarvis.Application.Abstractions;

public interface IAutomationRepository
{
    Task<Automation?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Automation>> ListByIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The household's automations, newest first.</summary>
    Task<IReadOnlyList<Automation>> ListForHouseholdAsync(Guid householdId, CancellationToken cancellationToken);

    /// <summary>The person's account automations, newest first.</summary>
    Task<IReadOnlyList<Automation>> ListForAccountAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Account and household automations the person wrote or that run with their rights.</summary>
    Task<IReadOnlyList<Automation>> ListInvolvingAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The ids of switched-on automations of a household, or with no household of a person's account.</summary>
    Task<IReadOnlyList<Guid>> ListEnabledIdsAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken);

    /// <summary>Switched-on automations whose scheduled time is not after <paramref name="now"/>.</summary>
    Task<IReadOnlyList<Automation>> ListDueScheduledAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Automations of any owner with this name, letter case aside; the caller checks the rights.</summary>
    Task<IReadOnlyList<Automation>> ListByNameAsync(string name, CancellationToken cancellationToken);

    Task<bool> HasRunAsync(Guid automationId, Guid triggerEventId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AutomationRun>> ListRunsAsync(Guid automationId, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<AutomationRun>> ListRunsByIdAsync(IReadOnlyCollection<Guid> runIds, CancellationToken cancellationToken);

    /// <summary>The newest run of each of the automations that has one.</summary>
    Task<IReadOnlyList<AutomationRun>> ListLastRunsAsync(IReadOnlyCollection<Guid> automationIds, CancellationToken cancellationToken);

    Task<AccountTimeZone?> FindTimeZoneAsync(Guid userId, CancellationToken cancellationToken);

    void AddTimeZone(AccountTimeZone timeZone);

    /// <summary>"Forget me": in the database at once.</summary>
    Task ForgetTimeZoneAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>"Forget me": in the database at once, the person is cleared from the runs they started.</summary>
    Task ForgetRunsOfUserAsync(Guid userId, CancellationToken cancellationToken);

    void Add(Automation automation);

    void AddRun(AutomationRun run);

    void Remove(Automation automation);

    /// <summary>
    /// In the database at once (2.36): runs that started before <paramref name="before"/> and are not among the newest
    /// <paramref name="keep"/> of their automation.
    /// </summary>
    Task DeleteExcessRunsAsync(DateTimeOffset before, int keep, CancellationToken cancellationToken);
}

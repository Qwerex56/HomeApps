using FluentResults;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations;

/// <summary>household-events 2.26: an account automation is its author's alone; a household one is its author's and the admins'.</summary>
internal sealed class AutomationAccess(IAutomationRepository automations, IHouseholdRoles roles)
{
    public async Task<Result<(Automation Automation, HouseholdRole? Role)>> ManageAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var automation = await automations.FindAsync(id, cancellationToken);
        if (automation is null)
        {
            return Result.Fail(AutomationErrors.NotFound);
        }

        if (automation.HouseholdId is not { } household)
        {
            return automation.AuthorUserId == userId ? (automation, null) : Result.Fail(AutomationErrors.NotFound);
        }

        var role = await roles.GetRoleAsync(household, userId, cancellationToken);
        if (role is null)
        {
            return Result.Fail(AutomationErrors.NotFound);
        }

        return role >= HouseholdRole.Admin || (role == HouseholdRole.Member && automation.AuthorUserId == userId)
            ? (automation, role)
            : Result.Fail(EventErrors.Forbidden);
    }

    /// <summary>
    /// Anyone who may know of the automation: the author of an account one, anybody of its household (the caller then checks
    /// what they may do).
    /// </summary>
    public async Task<Result<(Automation Automation, HouseholdRole? Role)>> ViewAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var automation = await automations.FindAsync(id, cancellationToken);
        return automation is null ? Result.Fail(AutomationErrors.NotFound) : await ViewAsync(automation, userId, cancellationToken);
    }

    /// <summary>The same for an automation already loaded.</summary>
    public async Task<Result<(Automation Automation, HouseholdRole? Role)>> ViewAsync(
        Automation automation, Guid userId, CancellationToken cancellationToken)
    {
        if (automation.HouseholdId is not { } household)
        {
            return automation.AuthorUserId == userId ? (automation, null) : Result.Fail(AutomationErrors.NotFound);
        }

        var role = await roles.GetRoleAsync(household, userId, cancellationToken);
        return role is null ? Result.Fail(AutomationErrors.NotFound) : (automation, role);
    }

    /// <summary>The role of anyone in the household, a Guest included.</summary>
    public async Task<Result<HouseholdRole>> MemberOrGuestAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
        await roles.GetRoleAsync(householdId, userId, cancellationToken) is { } role ? role : Result.Fail(EventErrors.HouseholdNotFound);

    /// <summary>The role of someone who may have automations in the household: Member or higher.</summary>
    public async Task<Result<HouseholdRole>> MemberAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
        await roles.GetRoleAsync(householdId, userId, cancellationToken) switch
        {
            null => Result.Fail(EventErrors.HouseholdNotFound),
            HouseholdRole.Guest => Result.Fail(EventErrors.Forbidden),
            { } role => role,
        };
}

using HomeApps.Contracts.Households;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>automations 2.8, 2.32: who may do what with an automation; <c>role</c> is the person's in its household.</summary>
internal static class AutomationPermissions
{
    public static bool CanEdit(Automation automation, Guid userId, HouseholdRole? role) =>
        automation.HouseholdId is null
            ? automation.AuthorUserId == userId
            : role >= HouseholdRole.Admin || (role == HouseholdRole.Member && automation.AuthorUserId == userId);

    /// <summary>Whether the person may press "run" on a manual automation; whether it is switched on is another matter.</summary>
    public static bool CanRun(Automation automation, Guid userId, HouseholdRole? role)
    {
        if (automation.Graph.Manual is null)
        {
            return false;
        }

        if (automation.HouseholdId is null)
        {
            return automation.AuthorUserId == userId;
        }

        // Without an admin's approval only the author may run it (and one that waits or was refused is off for them too).
        if (automation.AuthorOnlyRun || automation.ApprovalStatus != ApprovalStatus.Approved)
        {
            return automation.AuthorUserId == userId && role >= HouseholdRole.Member;
        }

        return role switch
        {
            null => false,
            HouseholdRole.Guest => automation.AllowGuests,
            HouseholdRole.Member => automation.AllowMembersToRun,
            _ => true,
        };
    }

    /// <summary>What the person's list shows: their own and what they may run; admins see everything.</summary>
    public static bool IsListed(Automation automation, Guid userId, HouseholdRole? role) =>
        CanEdit(automation, userId, role)
        || (CanRun(automation, userId, role) && automation is { Enabled: true, ApprovalStatus: ApprovalStatus.Approved });
}

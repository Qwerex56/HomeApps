using HomeApps.Contracts.Households;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Events;

/// <summary>household-events 2.3: what a role in a household may see of that household's events.</summary>
public static class EventAudience
{
    public static bool CanSee(HouseholdRole? role, EventVisibility visibility, bool isLocation) => role switch
    {
        HouseholdRole.Guest => visibility == EventVisibility.Guest && !isLocation,
        HouseholdRole.Member => visibility is EventVisibility.Guest or EventVisibility.Member,
        HouseholdRole.Admin or HouseholdRole.Owner => visibility is not EventVisibility.OwnerOnly,
        _ => false,
    };
}

using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>A household's automation acts in that household or on a person's own account, never in another household.</summary>
internal static class ToolScope
{
    public static bool Fits(Guid? householdId, AutomationTool tool, FlowAction action)
    {
        if (action.HasUnclearHousehold())
        {
            return false;
        }

        if (householdId is not { } household)
        {
            return true;
        }

        // A device's tool must be this household's: one without a household is on a person's own computer.
        if ((tool.Kind == ToolSourceKind.Devices || tool.HouseholdId is not null) && tool.HouseholdId != household)
        {
            return false;
        }

        var named = action.ArgumentHousehold();

        return named is null || (Guid.TryParse(named, out var id) && id == household)
            || (tool.Kind == ToolSourceKind.HomeMix && named == FlowAction.MyAccount);
    }
}

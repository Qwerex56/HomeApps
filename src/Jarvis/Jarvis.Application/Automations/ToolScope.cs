using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>A household's automation acts in that household or on a person's own account, never in another household.</summary>
internal static class ToolScope
{
    public static bool Fits(Guid? householdId, AutomationTool tool, FlowAction action)
    {
        var named = action.ArgumentHousehold();
        if (householdId is not { } household)
        {
            return true;
        }

        if (tool.HouseholdId is { } own && own != household)
        {
            return false;
        }

        return named is null || (Guid.TryParse(named, out var id) && id == household)
            || (tool.Kind == ToolSourceKind.HomeMix && named == FlowAction.MyAccount);
    }
}

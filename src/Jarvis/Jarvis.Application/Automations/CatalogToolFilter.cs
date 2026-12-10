using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;

namespace Jarvis.Application.Automations;

/// <summary>Which of a person's tools an automation of a household, or of their account, may name.</summary>
internal static class CatalogToolFilter
{
    public static bool InScope(AutomationTool tool, Guid? householdId) =>
        !(tool.Kind == ToolSourceKind.Core && !tool.ReadOnly)
        && (householdId is not null || tool.Kind == ToolSourceKind.HomeMix)
        && !((tool.Kind == ToolSourceKind.Devices || tool.HouseholdId is not null) && (householdId is null || tool.HouseholdId != householdId));

    public static bool Allowed(AutomationTool tool, HouseholdCeiling? ceiling) =>
        ceiling is null || ceiling.AllowsForAutomation(new ToolSource(tool.SourceName, tool.SourceName, new Uri("http://source.invalid"), tool.Kind), true);
}

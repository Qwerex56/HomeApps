using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <param name="Type"><c>trigger_event</c>, <c>trigger_manual</c>, <c>trigger_schedule</c>, <c>condition</c>, <c>mcp_tool</c>, <c>notify</c> or <c>webhook</c>.</param>
/// <param name="Config">What the type needs: a trigger, a condition, a tool call, a notification or a webhook.</param>
public sealed record GraphNode(string Id, string Type, string? Label, GraphPosition Position, JsonElement? Config = null)
{
    public const string TriggerEvent = "trigger_event";
    public const string TriggerManual = "trigger_manual";
    public const string TriggerSchedule = "trigger_schedule";
    public const string Condition = "condition";

    public static bool IsTrigger(string type) => type is TriggerEvent or TriggerManual or TriggerSchedule;
}

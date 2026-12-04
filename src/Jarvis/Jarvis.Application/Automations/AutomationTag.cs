namespace Jarvis.Application.Automations;

/// <summary>The tag of a notification an automation sent, so its own event does not start the same loop again (2.29).</summary>
public static class AutomationTag
{
    private const string Prefix = "automation";

    public static string Of(Guid automationId, int depth) => $"{Prefix}:{automationId}:{depth}";

    public static (Guid? AutomationId, int Depth) Read(string? source, string? tag) =>
        source == "jarvis" && tag?.Split(':') is [Prefix, var id, var depth] && Guid.TryParse(id, out var parsed) && int.TryParse(depth, out var count)
            ? (parsed, count)
            : (null, 0);
}

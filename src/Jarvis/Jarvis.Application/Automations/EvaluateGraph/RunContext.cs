using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>automations 2.21, 2.34: the data of one run, kept in memory only and never over 64 KB.</summary>
internal sealed class RunContext
{
    public const int MaxBytes = 64 * 1024;

    private readonly JsonObject _nodes;

    private RunContext(ExpressionScope scope, JsonObject nodes)
    {
        Scope = scope;
        _nodes = nodes;
    }

    public ExpressionScope Scope { get; }

    public static RunContext Start(
        AutomationSignal signal, TimeZoneInfo zone, DateTimeOffset now, RunPeople? people = null)
    {
        var manual = signal.Source == AutomationNotices.RunSource && signal.Type == "manual";
        var trigger = new JsonObject
        {
            ["data"] = Node(signal.Data),
            ["source"] = signal.Source,
            ["type"] = signal.Type,
            ["summary"] = signal.Summary,
            ["at"] = Time(signal.OccurredAt, zone),
            ["by"] = people?.By?.ToString(),
            ["via"] = people?.Via,
        };
        if (signal.Source == AutomationNotices.RunSource && signal.Type == "schedule")
        {
            trigger["slot"] = Time(signal.OccurredAt, zone);
        }

        var nodes = new JsonObject();
        var data = new JsonObject
        {
            ["trigger"] = trigger,
            ["input"] = manual ? Node(signal.Data) : new JsonObject(),
            ["nodes"] = nodes,
            ["now"] = Time(now, zone),
            ["household"] = new JsonObject { ["name"] = people?.Household },
            ["me"] = new JsonObject { ["name"] = people?.Name },
        };
        return new RunContext(new ExpressionScope(data, zone, now), nodes);
    }

    /// <summary>Keeps what a node produced; <c>false</c> when it would not fit, and then nothing of it is kept.</summary>
    public bool TryAdd(string nodeId, JsonObject result)
    {
        _nodes[nodeId] = result;
        if (Encoding.UTF8.GetByteCount(Scope.Data.ToJsonString()) <= MaxBytes)
        {
            return true;
        }

        _nodes.Remove(nodeId);
        return false;
    }

    private static string Time(DateTimeOffset at, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(at, zone).ToString("O", CultureInfo.InvariantCulture);

    private static JsonNode? Node(JsonElement? value) => value is { } element ? JsonSerializer.SerializeToNode(element) : null;
}

using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>
/// automations 2.1: a flow as a tree of nodes. It runs level by level from the trigger; the siblings of a level run
/// in the order of their <c>Y</c> and id (A11).
/// </summary>
public sealed record AutomationGraph(int Version, IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges)
{
    public const int CurrentVersion = 2;

    private const double ColumnWidth = 280;
    private const double RowHeight = 120;

    public GraphNode? TriggerNode => Nodes.FirstOrDefault(n => GraphNode.IsTrigger(n.Type));

    /// <summary>The event waited for; <c>null</c> for a manual or scheduled flow.</summary>
    public FlowTrigger? Trigger => TriggerConfig<FlowTrigger>(GraphNode.TriggerEvent);

    public ManualTriggerConfig? Manual => TriggerConfig<ManualTriggerConfig>(GraphNode.TriggerManual);

    public ScheduleConfig? Schedule => TriggerConfig<ScheduleConfig>(GraphNode.TriggerSchedule);

    /// <summary><c>Household</c> or <c>Account</c>, whatever the kind of trigger.</summary>
    public string? TriggerScope =>
        TriggerNode?.Config is { ValueKind: JsonValueKind.Object } config && config.TryGetProperty("scope", out var scope)
        && scope.ValueKind == JsonValueKind.String ? scope.GetString() : null;

    /// <summary>One in an automation; a scene may have several (2.39).</summary>
    public IReadOnlyList<GraphNode> TriggerNodes() => [.. Nodes.Where(n => GraphNode.IsTrigger(n.Type))];

    public GraphNode? ManualNode() => Nodes.FirstOrDefault(n => n.Type == GraphNode.TriggerManual);

    public IReadOnlyList<(GraphNode Node, FlowTrigger Trigger)> EventTriggers() => Configs<FlowTrigger>(GraphNode.TriggerEvent);

    public IReadOnlyList<(GraphNode Node, ScheduleConfig Schedule)> Schedules() => Configs<ScheduleConfig>(GraphNode.TriggerSchedule);

    public IReadOnlyList<(GraphNode Node, AutomationCallConfig Call)> Calls() => Configs<AutomationCallConfig>(GraphNode.AutomationCall);

    private List<(GraphNode, T)> Configs<T>(string type) =>
        [.. Nodes.Where(n => n.Type == type && n.Config is not null).Select(n => (n, n.Config!.Value.Deserialize<T>(FlowDefinition.Json)!))];

    /// <summary>The graph a flow of the first version stands for: <c>trigger → condition? → then / else</c>.</summary>
    public static AutomationGraph FromFlow(FlowTrigger trigger, FlowCondition? condition, FlowActions actions)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(actions);
        var nodes = new List<GraphNode> { new("trigger", GraphNode.TriggerEvent, null, new GraphPosition(80, 80), Config(trigger)) };
        var edges = new List<GraphEdge>();
        var parent = "trigger";
        if (condition is not null)
        {
            nodes.Add(new GraphNode("condition", GraphNode.Condition, null, new GraphPosition(80 + ColumnWidth, 80), Config(condition)));
            edges.Add(new GraphEdge("e_condition", "trigger", GraphEdge.Out, "condition"));
            parent = "condition";
        }

        Branch(nodes, edges, parent, condition is null ? GraphEdge.Out : GraphEdge.True, "then", actions.Then, 0);
        Branch(nodes, edges, parent, GraphEdge.False, "else", actions.Else, actions.Then.Count);
        return new AutomationGraph(CurrentVersion, nodes, edges);
    }

    /// <summary>The nodes below the triggers by level; each level is in the order it runs.</summary>
    public IReadOnlyList<IReadOnlyList<GraphNode>> Levels()
    {
        var levels = new List<IReadOnlyList<GraphNode>>();
        var current = TriggerNodes().ToList();
        var seen = current.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        while (true)
        {
            var next = current
                .SelectMany(parent => Edges.Where(e => e.From == parent.Id))
                .Select(e => Nodes.FirstOrDefault(n => n.Id == e.To))
                .OfType<GraphNode>()
                .Where(n => seen.Add(n.Id))
                .OrderBy(n => n.Position.Y).ThenBy(n => n.Id, StringComparer.Ordinal)
                .ToList();
            if (next.Count == 0)
            {
                return levels;
            }

            levels.Add(next);
            current = next;
        }
    }

    /// <summary>Whether every way from the trigger begins with Jarvis: without him nothing of the flow can run.</summary>
    public bool StartsOnlyWithJarvis() =>
        Levels() is [var first, ..] && first.All(n => n.Type == FlowAction.AskJarvis);

    public IEnumerable<GraphNode> Below(string nodeId, string port) =>
        Edges.Where(e => e.From == nodeId && e.FromPort == port)
            .Select(e => Nodes.FirstOrDefault(n => n.Id == e.To)).OfType<GraphNode>()
            .OrderBy(n => n.Position.Y).ThenBy(n => n.Id, StringComparer.Ordinal);

    public IEnumerable<(GraphNode Node, FlowCondition Condition)> Conditions() =>
        Levels().SelectMany(l => l).Where(n => n.Type == GraphNode.Condition && n.Config is not null)
            .Select(n => (n, n.Config!.Value.Deserialize<FlowCondition>(FlowDefinition.Json)!));

    /// <summary>The action a node stands for, or <c>null</c> for a node that is not one.</summary>
    public static FlowAction? ActionOf(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Config is not { } config)
        {
            return null;
        }

        return node.Type switch
        {
            FlowAction.McpTool => new FlowAction(
                FlowAction.McpTool, config.TryGetProperty("tool", out var tool) && tool.ValueKind == JsonValueKind.String ? tool.GetString() : null,
                config.TryGetProperty("args", out var args) ? args : null),
            FlowAction.Notification => new FlowAction(FlowAction.Notification, Notify: config.Deserialize<FlowNotify>(FlowDefinition.Json)),
            FlowAction.WebhookCall => new FlowAction(FlowAction.WebhookCall, Webhook: config.Deserialize<FlowWebhook>(FlowDefinition.Json)),
            FlowAction.AskJarvis => new FlowAction(FlowAction.AskJarvis, Jarvis: Sorted(config.Deserialize<FlowJarvis>(FlowDefinition.Json))),
            _ => null,
        };
    }

    /// <summary>The fields by name, so a confirmation does not depend on the order the database gives them back in.</summary>
    private static FlowJarvis? Sorted(FlowJarvis? jarvis) => jarvis?.ResponseSchema is { } schema
        ? jarvis with { ResponseSchema = new SortedDictionary<string, string>(schema.ToDictionary(), StringComparer.Ordinal) }
        : jarvis;

    /// <summary>
    /// Every action of the graph in running order; <c>Then</c> are those that do not sit below a "false" way out of a
    /// condition, <c>Else</c> the rest. For a flow of the first version this is exactly what it was saved with, which
    /// is what keeps a confirmation given then valid (2.4).
    /// </summary>
    public FlowActions Actions()
    {
        var otherwise = new HashSet<string>(StringComparer.Ordinal);
        var then = new List<FlowAction>();
        var rest = new List<FlowAction>();
        foreach (var level in Levels())
        {
            foreach (var node in level)
            {
                var parent = Edges.First(e => e.To == node.Id);
                if (parent.FromPort == GraphEdge.False || otherwise.Contains(parent.From))
                {
                    otherwise.Add(node.Id);
                }

                if (ActionOf(node) is { } action)
                {
                    (otherwise.Contains(node.Id) ? rest : then).Add(action);
                }
            }
        }

        return new FlowActions(then, rest);
    }

    private T? TriggerConfig<T>(string type)
        where T : class =>
        Nodes.FirstOrDefault(n => n.Type == type)?.Config is { } config ? config.Deserialize<T>(FlowDefinition.Json) : null;

    private static void Branch(
        List<GraphNode> nodes, List<GraphEdge> edges, string parent, string port, string prefix, IReadOnlyList<FlowAction> actions, int firstRow)
    {
        for (var i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            var id = $"{prefix}_{i + 1}";
            nodes.Add(new GraphNode(id, action.Kind, null, new GraphPosition(80 + (2 * ColumnWidth), 80 + ((firstRow + i) * RowHeight)), Config(action)));
            edges.Add(new GraphEdge($"e_{id}", parent, port, id));
        }
    }

    private static JsonElement Config<T>(T value) => JsonSerializer.SerializeToElement(value, FlowDefinition.Json);

    private static JsonElement Config(FlowAction action) => action.Kind switch
    {
        FlowAction.Notification => Config(action.Notify),
        FlowAction.WebhookCall => Config(action.Webhook),
        FlowAction.AskJarvis => Config(action.Jarvis),
        _ => Config(new { tool = action.Tool, args = action.Args }),
    };
}

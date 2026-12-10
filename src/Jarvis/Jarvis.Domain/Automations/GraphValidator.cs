using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.2, 2.34: the shape of a graph and the limits it must keep, said per node where one is to blame.</summary>
public static class GraphValidator
{
    public const int MaxNodes = 30;
    public const int MaxJsonLength = 32 * 1024;

    private static readonly string[] Types =
        [GraphNode.TriggerEvent, GraphNode.TriggerManual, GraphNode.TriggerSchedule, GraphNode.Condition, FlowAction.McpTool, FlowAction.Notification, FlowAction.WebhookCall];

    public static IReadOnlyList<GraphError> Validate(AutomationGraph? graph, AutomationKind kind = AutomationKind.Automation)
    {
        if (graph is null || graph.Nodes is null || graph.Edges is null || graph.Version != AutomationGraph.CurrentVersion)
        {
            return [new GraphError(null, "The graph is missing or of an unknown version.")];
        }

        var errors = new List<GraphError>();
        if (graph.Nodes.Count == 0 || graph.Nodes.Count > MaxNodes)
        {
            errors.Add(new GraphError(null, $"A flow has 1 to {MaxNodes} nodes."));
            return errors;
        }

        if (JsonSerializer.Serialize(graph, FlowDefinition.Json).Length > MaxJsonLength)
        {
            errors.Add(new GraphError(null, $"A flow takes at most {MaxJsonLength / 1024} KB."));
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in graph.Nodes)
        {
            if (node is null || string.IsNullOrWhiteSpace(node.Id) || !ids.Add(node.Id))
            {
                errors.Add(new GraphError(node?.Id, "A node needs an id of its own."));
            }
            else if (node.Position is null || !Types.Contains(node.Type))
            {
                errors.Add(new GraphError(node.Id, "This kind of node is not known."));
            }
            else if (!ConfigIsValid(node))
            {
                errors.Add(new GraphError(node.Id, "The settings of this node are not valid."));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        var triggers = graph.Nodes.Where(n => GraphNode.IsTrigger(n.Type)).ToList();
        if (kind == AutomationKind.Automation ? triggers.Count != 1 : triggers.Count == 0)
        {
            var message = kind == AutomationKind.Automation ? "An automation has exactly one trigger." : "A scene has at least one trigger.";
            errors.AddRange(triggers.Count > 1
                ? triggers.Skip(1).Select(t => new GraphError(t.Id, message))
                : [new GraphError(null, message)]);
        }

        if (!graph.Nodes.Any(n => n.Type is FlowAction.McpTool or FlowAction.Notification or FlowAction.WebhookCall))
        {
            errors.Add(new GraphError(null, "A flow needs at least one action."));
        }

        foreach (var edge in graph.Edges)
        {
            if (edge is null || string.IsNullOrWhiteSpace(edge.From) || string.IsNullOrWhiteSpace(edge.To))
            {
                errors.Add(new GraphError(null, "A connection is missing its endpoints."));
                continue;
            }

            var from = graph.Nodes.FirstOrDefault(n => n.Id == edge.From);
            if (from is null || graph.Nodes.All(n => n.Id != edge.To))
            {
                errors.Add(new GraphError(from?.Id ?? edge.To, "A connection leads to a node that is not there."));
            }
            else if (!(from.Type == GraphNode.Condition ? edge.FromPort is GraphEdge.True or GraphEdge.False : edge.FromPort == GraphEdge.Out))
            {
                errors.Add(new GraphError(from.Id, "A connection leaves this node by a way it does not have."));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        foreach (var node in graph.Nodes)
        {
            var incoming = graph.Edges.Count(e => e.To == node.Id);
            if (GraphNode.IsTrigger(node.Type) ? incoming > 0 : incoming != 1)
            {
                errors.Add(new GraphError(node.Id, GraphNode.IsTrigger(node.Type)
                    ? "Nothing leads into a trigger."
                    : "Exactly one connection must lead into this node."));
            }
        }

        // With every node entered once, whatever the trigger does not reach hangs in a cycle of its own.
        if (errors.Count == 0)
        {
            var reached = triggers.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
            var frontier = reached.ToList();
            while (frontier.Count > 0)
            {
                frontier = [.. graph.Edges.Where(e => frontier.Contains(e.From)).Select(e => e.To).Where(reached.Add)];
            }

            errors.AddRange(graph.Nodes.Where(n => !reached.Contains(n.Id)).Select(n => new GraphError(n.Id, "This node is part of a loop or cannot be reached.")));
        }

        return errors;
    }

    private static bool ConfigIsValid(GraphNode node)
    {
        if (node.Config is not { ValueKind: JsonValueKind.Object } config)
        {
            return false;
        }

        try
        {
            return node.Type switch
            {
                GraphNode.TriggerEvent => FlowDefinition.IsValidTrigger(config.Deserialize<FlowTrigger>(FlowDefinition.Json)),
                GraphNode.TriggerManual => config.Deserialize<ManualTriggerConfig>(FlowDefinition.Json)?.IsValid() == true,
                GraphNode.TriggerSchedule => config.Deserialize<ScheduleConfig>(FlowDefinition.Json)?.IsValid() == true,
                GraphNode.Condition => FlowDefinition.IsValidCondition(config.Deserialize<FlowCondition>(FlowDefinition.Json)),
                _ => FlowDefinition.IsValidAction(AutomationGraph.ActionOf(node)),
            };
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

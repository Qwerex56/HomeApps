using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.2, 2.34: the shape of a graph and the limits it must keep, said per node where one is to blame.</summary>
public static class GraphValidator
{
    public const int MaxNodes = 30;
    public const int MaxJsonLength = 32 * 1024;

    private static readonly string[] Types =
        [GraphNode.TriggerEvent, GraphNode.TriggerManual, GraphNode.TriggerSchedule, GraphNode.Condition, GraphNode.Filter, FlowAction.McpTool, FlowAction.Notification, FlowAction.WebhookCall, FlowAction.AskJarvis, GraphNode.Output, GraphNode.AutomationCall];

    /// <summary>2.39: what a scene is made of, besides its triggers.</summary>
    private static readonly string[] SceneTypes = [GraphNode.Condition, GraphNode.Filter, GraphNode.AutomationCall];

    private static readonly string[] Roots = ["trigger", "input", "nodes", "now", "household", "me"];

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

        if (kind == AutomationKind.Scene)
        {
            errors.AddRange(graph.Nodes.Where(n => !GraphNode.IsTrigger(n.Type) && !SceneTypes.Contains(n.Type))
                .Select(n => new GraphError(n.Id, "A scene only runs automations, with conditions and filters between them.")));
            errors.AddRange(triggers.Where(t => t.Type == GraphNode.TriggerManual).Skip(1)
                .Select(t => new GraphError(t.Id, "A scene has at most one manual trigger.")));
            errors.AddRange(triggers.Where(t => ScopeOf(t) != graph.TriggerScope)
                .Select(t => new GraphError(t.Id, "The triggers of a scene are of one scope.")));
        }
        else
        {
            // 2.41: only a scene calls automations.
            errors.AddRange(graph.Nodes.Where(n => n.Type == GraphNode.AutomationCall)
                .Select(n => new GraphError(n.Id, "Only a scene runs automations.")));
        }

        if (!graph.Nodes.Any(n => n.Type is FlowAction.McpTool or FlowAction.Notification or FlowAction.WebhookCall or FlowAction.AskJarvis or GraphNode.Output or GraphNode.AutomationCall))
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

        foreach (var output in graph.Nodes.Where(n => n.Type == GraphNode.Output))
        {
            if (graph.Manual is null)
            {
                errors.Add(new GraphError(output.Id, "Only a manual automation has an output."));
            }
            else if (graph.Edges.Any(e => e.From == output.Id))
            {
                errors.Add(new GraphError(output.Id, "Nothing comes after an output."));
            }
        }

        if (errors.Count == 0)
        {
            errors.AddRange(ExpressionErrors(graph));
        }

        return errors;
    }

    private static string? ScopeOf(GraphNode trigger) =>
        trigger.Config!.Value.TryGetProperty("scope", out var scope) && scope.ValueKind == JsonValueKind.String ? scope.GetString() : null;

    /// <summary>automations 2.21, 2.22: every expression parses, and names only what is there when its node runs.</summary>
    private static IEnumerable<GraphError> ExpressionErrors(AutomationGraph graph)
    {
        var account = graph.TriggerScope == "Account";
        foreach (var node in graph.Levels().SelectMany(l => l))
        {
            if (Problem(node, Producers(graph, node), account) is { } problem)
            {
                yield return new GraphError(node.Id, problem);
            }
        }
    }

    /// <summary>The blocks on the way from the trigger to this one that leave data behind.</summary>
    private static HashSet<string> Producers(AutomationGraph graph, GraphNode node)
    {
        var producers = new HashSet<string>(StringComparer.Ordinal);
        var id = node.Id;
        while (graph.Edges.FirstOrDefault(e => e.To == id) is { } edge)
        {
            id = edge.From;
            var type = graph.Nodes.First(n => n.Id == id).Type;
            if (!GraphNode.IsTrigger(type) && type is not (GraphNode.Condition or GraphNode.Output))
            {
                producers.Add(id);
            }
        }

        return producers;
    }

    private static string? Problem(GraphNode node, HashSet<string> producers, bool account)
    {
        try
        {
            foreach (var expression in NodeExpressions.Of(node))
            {
                var root = (string)expression.Path[0];
                if (!Roots.Contains(root))
                {
                    return $"Unknown data \"{expression.Text}\".";
                }

                if (root == "nodes" && (expression.Path.Count < 2 || expression.Path[1] is not string id || !producers.Contains(id)))
                {
                    return $"\"{expression.Text}\" names no block with data on the way to this one.";
                }

                if (account && root is "me" or "household")
                {
                    return $"\"{expression.Text}\" is known only in a household's automation.";
                }
            }

            return null;
        }
        catch (ExpressionException exception)
        {
            return exception.Message;
        }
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
                GraphNode.Filter => FlowDefinition.IsValidFilter(config.Deserialize<FilterConfig>(FlowDefinition.Json)),
                GraphNode.Output => FlowDefinition.IsValidOutput(config.Deserialize<OutputConfig>(FlowDefinition.Json)),
                GraphNode.AutomationCall => config.Deserialize<AutomationCallConfig>(FlowDefinition.Json) is { } call
                    && call.AutomationId != Guid.Empty && call.Inputs is null or { ValueKind: JsonValueKind.Object or JsonValueKind.Null }
                    && config.GetRawText().Length <= FlowDefinition.MaxJsonLength,
                _ => FlowDefinition.IsValidAction(AutomationGraph.ActionOf(node)),
            };
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

using System.Text.Json;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>
/// automations 2.2, 2.3, A11: runs a graph level by level from the trigger, siblings in the order of (Y, id), one after
/// another. A node that fails stops its own branch only; the rest goes on. Work goes through <see cref="ActionExecutor"/>,
/// so every rule of the first version (gateway checks, ceilings, throttle, log) holds for each node.
/// </summary>
internal sealed class GraphExecutor(ActionExecutor actions, TimeProvider time)
{
    internal static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(15);
    internal static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Whether, for this event's data, any action is reached or a condition says "no" for a reason other than the value:
    /// a flow with nothing to do leaves no run.
    /// </summary>
    public static bool HasWork(AutomationGraph graph, JsonElement? data)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var taken = new HashSet<(string, string)> { (graph.TriggerNode?.Id ?? string.Empty, GraphEdge.Out) };
        foreach (var node in graph.Levels().SelectMany(l => l))
        {
            if (!graph.Edges.Any(e => e.To == node.Id && taken.Contains((e.From, e.FromPort))))
            {
                continue;
            }

            if (node.Type == GraphNode.Condition)
            {
                var condition = node.Config!.Value.Deserialize<FlowCondition>(FlowDefinition.Json);
                var holds = FlowDefinition.Holds(condition, data);
                if (!holds && FlowDefinition.Mismatch(condition, data) is not null)
                {
                    // A "no" for want of a field or a number is worth a run: the history says why (2.13).
                    return true;
                }

                taken.Add((node.Id, holds ? GraphEdge.True : GraphEdge.False));
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    public async Task<GraphRunResult> RunAsync(
        Automation automation, AutomationGraph graph, AutomationSignal signal, HouseholdCeiling? ceiling,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(automation);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(signal);
        var started = time.GetTimestamp();
        var results = new List<NodeExecutionResult>();
        var taken = new HashSet<(string, string)> { (graph.TriggerNode?.Id ?? string.Empty, GraphEdge.Out) };
        foreach (var node in graph.Levels().SelectMany(l => l))
        {
            if (!graph.Edges.Any(e => e.To == node.Id && taken.Contains((e.From, e.FromPort))))
            {
                continue;
            }

            var at = time.GetTimestamp();
            NodeExecutionResult result;
            if (node.Type == GraphNode.Condition)
            {
                var condition = node.Config!.Value.Deserialize<FlowCondition>(FlowDefinition.Json);
                var holds = FlowDefinition.Holds(condition, signal.Data);
                var why = holds ? null : FlowDefinition.Mismatch(condition, signal.Data);
                result = new NodeExecutionResult(
                    node, AutomationRunStatus.Succeeded, holds ? "tak" : why is null ? "nie" : $"nie: {why}", null,
                    time.GetElapsedTime(at), holds ? GraphEdge.True : GraphEdge.False);
            }
            else
            {
                var left = TotalTimeout - time.GetElapsedTime(started);
                if (left <= TimeSpan.Zero)
                {
                    result = new NodeExecutionResult(
                        node, AutomationRunStatus.Failed, null, $"{Name(node)}: przekroczono limit czasu ({TotalTimeout.TotalSeconds:0} s).", TimeSpan.Zero);
                }
                else
                {
                    var (status, summary, error) = await actions.RunAsync(
                        automation, [AutomationGraph.ActionOf(node)!], signal, ceiling, left < StepTimeout ? left : StepTimeout,
                        cancellationToken);
                    result = new NodeExecutionResult(
                        node, status, summary, error is null ? null : $"{Name(node)}: {error}", time.GetElapsedTime(at), GraphEdge.Out);
                }
            }

            results.Add(result);
            if (result.Status != AutomationRunStatus.Failed)
            {
                taken.Add((node.Id, result.Port ?? GraphEdge.Out));
            }
        }

        return Conclude(results);
    }

    private static GraphRunResult Conclude(List<NodeExecutionResult> results)
    {
        var work = results.Where(r => r.Node.Type != GraphNode.Condition).ToList();
        var failed = work.Any(r => r.Status == AutomationRunStatus.Failed);
        var status = failed
            ? work.Any(r => r.Status == AutomationRunStatus.Succeeded) ? AutomationRunStatus.PartialFailure : AutomationRunStatus.Failed
            : work.Any(r => r.Status == AutomationRunStatus.Skipped) ? AutomationRunStatus.Skipped
            : AutomationRunStatus.Succeeded;
        return new GraphRunResult(
            status, Joined(work.Select(r => r.Summary)), Joined(work.Select(r => r.Error)), [.. results.Select(r => r.ToStep())]);
    }

    private static string Name(GraphNode node) => node.Label ?? node.Id;

    private static bool Holds(GraphNode node, JsonElement? data) =>
        FlowDefinition.Holds(node.Config!.Value.Deserialize<FlowCondition>(FlowDefinition.Json), data);

    private static string? Joined(IEnumerable<string?> lines)
    {
        var text = string.Join(" ", lines.Where(l => !string.IsNullOrEmpty(l)));
        return text.Length == 0 ? null : text;
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>
/// automations 2.2, 2.3, A11: runs a graph level by level from the trigger, siblings in the order of (Y, id), one after
/// another. A node that fails stops its own branch only; the rest goes on. Work goes through <see cref="ActionExecutor"/>,
/// so every rule of the first version (gateway checks, ceilings, throttle, log) holds for each node.
/// </summary>
internal sealed class GraphExecutor(ActionExecutor actions, JarvisNode jarvis, CallNode calls, TimeProvider time)
{
    internal static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(15);
    internal static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan SceneTimeout = TimeSpan.FromSeconds(120);

    private const string TooMuchData = "dane przebiegu przekraczają 64 KB.";

    /// <summary>
    /// Whether, for this event's data, any other block is reached or a condition says "no" because a number met text or an
    /// expression cannot be worked out: a flow with nothing to do leaves no run.
    /// </summary>
    public static bool HasWork(AutomationGraph graph, AutomationSignal signal, ExpressionScope scope)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(signal);
        var taken = Start(graph, signal);
        foreach (var node in graph.Levels().SelectMany(l => l))
        {
            if (!graph.Edges.Any(e => e.To == node.Id && taken.Contains((e.From, e.FromPort))))
            {
                continue;
            }

            if (node.Type != GraphNode.Condition)
            {
                return true;
            }

            var condition = node.Config!.Value.Deserialize<FlowCondition>(FlowDefinition.Json)!;
            try
            {
                var read = Reader(signal, scope);
                var holds = FlowDefinition.Holds(condition.Op, condition.Rules, read);

                // A "no" because a number met text is worth a run: the history says why (2.13). An absent field is not: events carry only what changed.
                if (!holds && condition.Rules.Any(r => read(r) is ({ } left, var right)
                    && FlowDefinition.Mismatch([r], _ => (left, right)) is not null))
                {
                    return true;
                }

                taken.Add((node.Id, holds ? GraphEdge.True : GraphEdge.False));
            }
            catch (ExpressionException)
            {
                return true;
            }
        }

        return false;
    }

    public async Task<GraphRunResult> RunAsync(
        Automation automation, AutomationGraph graph, AutomationSignal signal, HouseholdCeiling? ceiling, RunContext context,
        CancellationToken cancellationToken, bool dryRun = false,
        Guid? runId = null, Guid? by = null, TimeSpan? atMost = null)
    {
        ArgumentNullException.ThrowIfNull(automation);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(context);
        var started = time.GetTimestamp();
        var total = automation.Kind == AutomationKind.Scene ? SceneTimeout : TotalTimeout;
        total = atMost < total ? atMost.Value : total;
        var results = new List<NodeExecutionResult>();
        var outputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var taken = Start(graph, signal);
        foreach (var node in graph.Levels().SelectMany(l => l))
        {
            if (!graph.Edges.Any(e => e.To == node.Id && taken.Contains((e.From, e.FromPort))))
            {
                continue;
            }

            var at = time.GetTimestamp();
            var left = total - time.GetElapsedTime(started);
            NodeExecutionResult result;
            try
            {
                if (node.Type == GraphNode.Condition)
                {
                    result = Condition(node, signal, context.Scope);
                }
                else if (left <= TimeSpan.Zero)
                {
                    result = Failed(node, $"przekroczono limit czasu ({total.TotalSeconds:0} s).");
                }
                else if (node.Type == GraphNode.Filter)
                {
                    result = Filter(node, context);
                }
                else if (node.Type == GraphNode.Output)
                {
                    result = Output(node, context, outputs);
                }
                else if (node.Type == GraphNode.AutomationCall)
                {
                    result = dryRun
                        ? new NodeExecutionResult(node, AutomationRunStatus.Succeeded, ActionExecutor.DrySkip, null, TimeSpan.Zero, GraphEdge.Out, true)
                        : await calls.RunAsync(automation, node, signal, context, runId!.Value, by, left, cancellationToken);
                }
                else if (node.Type == FlowAction.AskJarvis)
                {
                    var asked = NodeRenderer.Action(AutomationGraph.ActionOf(node)!, context.Scope).Jarvis!;
                    var answer = await jarvis.RunAsync(automation, asked, ceiling, signal.Satellite, dryRun, left, cancellationToken);
                    var error = answer.Data is not null && !context.TryAdd(node.Id, answer.Data) ? TooMuchData : answer.Error;
                    result = new NodeExecutionResult(
                        node, error is null ? AutomationRunStatus.Succeeded : AutomationRunStatus.Failed, answer.Summary,
                        error is null ? null : $"{Name(node)}: {error}", TimeSpan.Zero, GraphEdge.Out, DailyLimit: answer.DailyLimit);
                }
                else
                {
                    var action = NodeRenderer.Action(AutomationGraph.ActionOf(node)!, context.Scope);
                    var (status, summary, error, data) = await actions.RunAsync(
                        automation, [action], signal, ceiling, left < StepTimeout ? left : StepTimeout, cancellationToken, dryRun);
                    if (data is not null && !context.TryAdd(node.Id, data))
                    {
                        (status, error) = (AutomationRunStatus.Failed, TooMuchData);
                    }

                    var leftOut = dryRun && summary == ActionExecutor.DrySkip && error is null;
                    result = new NodeExecutionResult(
                        node, leftOut ? AutomationRunStatus.Succeeded : status, summary, error is null ? null : $"{Name(node)}: {error}",
                        TimeSpan.Zero, GraphEdge.Out, leftOut);
                }
            }
            catch (ExpressionException exception)
            {
                result = Failed(node, exception.Message);
            }

            result = result with { Duration = time.GetElapsedTime(at) };
            results.Add(result);
            if (result.Status != AutomationRunStatus.Failed)
            {
                taken.Add((node.Id, result.Port ?? GraphEdge.Out));
            }
        }

        return Conclude(results, outputs);
    }

    /// <summary>The ways out of the triggers that fired.</summary>
    private static HashSet<(string, string)> Start(AutomationGraph graph, AutomationSignal signal) =>
        [.. (signal.From ?? [graph.TriggerNode?.Id ?? string.Empty]).Select(id => (id, GraphEdge.Out))];

    private static Func<FlowRule, (JsonElement? Left, JsonElement Right)> Reader(AutomationSignal signal, ExpressionScope scope) =>
        rule => (
            ExpressionParser.HasExpression(rule.Field)
                ? ExpressionEvaluator.EvaluateOrNull(rule.Field, scope)
                : FlowDefinition.Value(signal.Data, rule.Field),
            rule.Cmp == "isEmpty" ? rule.Value : NodeRenderer.Value(rule.Value, scope));

    private static NodeExecutionResult Condition(GraphNode node, AutomationSignal signal, ExpressionScope scope)
    {
        var condition = node.Config!.Value.Deserialize<FlowCondition>(FlowDefinition.Json)!;
        var read = Reader(signal, scope);
        var holds = FlowDefinition.Holds(condition.Op, condition.Rules, read);
        var why = holds ? null : FlowDefinition.Mismatch(condition.Rules, read);
        return new NodeExecutionResult(
            node, AutomationRunStatus.Succeeded, holds ? "tak" : why is null ? "nie" : $"nie: {why}", null, TimeSpan.Zero,
            holds ? GraphEdge.True : GraphEdge.False);
    }

    /// <summary>2.14: never stops the flow; an empty list is a result like any other.</summary>
    private static NodeExecutionResult Filter(GraphNode node, RunContext context)
    {
        var filter = node.Config!.Value.Deserialize<FilterConfig>(FlowDefinition.Json)!;
        var list = ExpressionEvaluator.Evaluate(filter.List, context.Scope);
        if (list.ValueKind != JsonValueKind.Array)
        {
            return Failed(node, "filtr potrzebuje listy.");
        }

        if (list.GetArrayLength() > FilterConfig.MaxInput)
        {
            return Failed(node, $"lista ma ponad {FilterConfig.MaxInput} elementów.");
        }

        var matching = list.EnumerateArray()
            .Where(item => FlowDefinition.Holds(filter.Op, filter.Rules, rule => (
                rule.Field == "." ? item : FlowDefinition.Value(item, rule.Field),
                NodeRenderer.Value(rule.Value, context.Scope))))
            .ToList();
        var kept = matching.Take(FilterConfig.MaxOutput).ToList();
        var data = new JsonObject
        {
            ["items"] = JsonSerializer.SerializeToNode(kept),
            ["count"] = matching.Count,
        };
        if (!context.TryAdd(node.Id, data))
        {
            return Failed(node, TooMuchData);
        }

        var summary = matching.Count > kept.Count
            ? $"{Name(node)}: pasuje {matching.Count}, obcięto do {FilterConfig.MaxOutput}."
            : $"{Name(node)}: pasuje {kept.Count}.";
        return new NodeExecutionResult(node, AutomationRunStatus.Succeeded, summary, null, TimeSpan.Zero, GraphEdge.Out);
    }

    /// <summary>2.20: all values or none: one that is missing leaves no half of an answer.</summary>
    private static NodeExecutionResult Output(GraphNode node, RunContext context, Dictionary<string, JsonElement> outputs)
    {
        var config = node.Config!.Value.Deserialize<OutputConfig>(FlowDefinition.Json)!;
        var values = config.Values.ToDictionary(v => v.Key, v => NodeRenderer.Value(v.Value, context.Scope), StringComparer.Ordinal);
        if (!context.TryAdd(node.Id, JsonSerializer.SerializeToNode(values)!.AsObject()))
        {
            return Failed(node, TooMuchData);
        }

        foreach (var (name, value) in values)
        {
            outputs[name] = value;
        }

        var summary = string.Join(", ", values.Select(v => $"{v.Key}={ExpressionEvaluator.Text(v.Value)}"));
        return new NodeExecutionResult(node, AutomationRunStatus.Succeeded, summary, null, TimeSpan.Zero, GraphEdge.Out);
    }

    private static NodeExecutionResult Failed(GraphNode node, string error) =>
        new(node, AutomationRunStatus.Failed, null, $"{Name(node)}: {error}", TimeSpan.Zero);

    private static GraphRunResult Conclude(List<NodeExecutionResult> results, Dictionary<string, JsonElement> outputs)
    {
        var work = results.Where(r => r.Node.Type != GraphNode.Condition).ToList();
        var failed = results.Any(r => r.Status == AutomationRunStatus.Failed);
        var status = failed
            ? work.Any(r => r.Status == AutomationRunStatus.Succeeded) ? AutomationRunStatus.PartialFailure : AutomationRunStatus.Failed
            : work.Count == 0 || work.Any(r => r.Status == AutomationRunStatus.Skipped) ? AutomationRunStatus.Skipped
            : AutomationRunStatus.Succeeded;

        // An output's values and Jarvis's words stay in their step, which only those who may edit read; the run's summary
        // does not repeat them.
        var errors = results.Where(r => r.Error is not null).ToList();
        return new GraphRunResult(
            status, Joined(work.Where(r => r.Node.Type != GraphNode.Output)
                .Select(r => r.Node.Type != FlowAction.AskJarvis ? r.Summary : r.Error is null ? "Zapytano Jarvisa" : null)),
            Joined(results.Select(r => r.Error)), [.. results.Select(r => r.ToStep())], outputs,
            errors.Count > 0 && errors.All(r => r.DailyLimit));
    }

    private static string Name(GraphNode node) => node.Label ?? node.Id;

    private static string? Joined(IEnumerable<string?> lines)
    {
        var text = string.Join(" ", lines.Where(l => !string.IsNullOrEmpty(l)));
        return text.Length == 0 ? null : text;
    }
}

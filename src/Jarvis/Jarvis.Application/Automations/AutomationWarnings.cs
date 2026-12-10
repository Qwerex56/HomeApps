using System.Text.RegularExpressions;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>
/// automations 2.28: the fields a flow names against what its trigger's source describes now. A source that is silent or
/// describes no fields gives no warning. A new kind of block with field references adds them to <see cref="References"/>.
/// </summary>
internal static partial class AutomationWarnings
{
    public static IReadOnlyList<AutomationWarning> Of(AutomationGraph graph, IReadOnlyList<KnownTrigger> known) =>
        [.. Branches(graph).SelectMany(branch =>
        {
            var trigger = branch.Trigger!;
            var source = known.FirstOrDefault(k => k.Source == trigger.Source && k.EventType == trigger.EventType && k.DeviceId == trigger.DeviceId);
            return source is null || source.Fields.Count == 0
                ? []
                : References(branch)
                    .Where(r => !Has(source.Fields, r.Field))
                    .Distinct()
                    .Select(r => new AutomationWarning(r.NodeId, r.Field, source.SourceName, source.SourceVersion));
        })];

    /// <summary>Whether any block names a field of the event it hangs under.</summary>
    public static bool NamesFields(AutomationGraph graph) => Branches(graph).Any(b => References(b).Any());

    /// <summary>Each event trigger with what hangs under it: a scene may have several (2.39).</summary>
    private static IEnumerable<AutomationGraph> Branches(AutomationGraph graph) => graph.EventTriggers().Select(t =>
    {
        var reached = new HashSet<string>(StringComparer.Ordinal) { t.Node.Id };
        var frontier = reached.ToList();
        while (frontier.Count > 0)
        {
            frontier = [.. graph.Edges.Where(e => frontier.Contains(e.From)).Select(e => e.To).Where(reached.Add)];
        }

        return new AutomationGraph(
            graph.Version, [.. graph.Nodes.Where(n => reached.Contains(n.Id))], [.. graph.Edges.Where(e => reached.Contains(e.From))]);
    });

    /// <summary>automations §4: what a scene calls was deleted or asks for other parameters now.</summary>
    public static IReadOnlyList<AutomationWarning> OfScene(AutomationGraph graph, IReadOnlyDictionary<Guid, Automation> found) =>
        [.. graph.Calls().SelectMany(c => found.GetValueOrDefault(c.Call.AutomationId) is { } child && child.Graph.Manual is { } manual
            ? SceneParameters.Problems(manual, c.Call).Select(name => new AutomationWarning(c.Node.Id, name, child.Name, null, "parameter"))
            : [new AutomationWarning(c.Node.Id, string.Empty, c.Node.Label ?? c.Node.Id, null, "missing_automation")])];

    public static IEnumerable<(string NodeId, string Field)> References(AutomationGraph graph)
    {
        if (graph.TriggerNode is { } node && graph.Trigger?.Field is { Length: > 0 } watched)
        {
            yield return (node.Id, watched);
        }

        foreach (var (block, condition) in graph.Conditions())
        {
            foreach (var rule in condition.Rules.Where(r => !ExpressionParser.HasExpression(r.Field)))
            {
                yield return (block.Id, rule.Field);
            }
        }

        // 2.28: expressions that read the event's data; one with a default does not need its field.
        foreach (var block in graph.Nodes)
        {
            foreach (var expression in NodeExpressions.TryOf(block))
            {
                if (expression.Path is ["trigger", "data", _, ..] && expression.Text.StartsWith("trigger.data.", StringComparison.Ordinal)
                    && expression.Functions.All(f => f.Name != "default"))
                {
                    yield return (block.Id, expression.Text["trigger.data.".Length..]);
                }
            }
        }
    }

    /// <summary>As the run reads it: the whole name first (devices namespace their values), then a path.</summary>
    private static bool Has(IReadOnlyList<EventField> fields, string path)
    {
        if (fields.Any(f => f.Name == path))
        {
            return true;
        }

        var parts = Index().Replace(path, string.Empty).Split('.');
        foreach (var (part, i) in parts.Select((p, i) => (p, i)))
        {
            var field = fields.FirstOrDefault(f => f.Name == part);
            if (field is null)
            {
                return false;
            }

            // Nothing is said about what is inside: anything below it may exist.
            if (i == parts.Length - 1 || field.Fields is null)
            {
                return i == parts.Length - 1 || field.Type is "object" or "array";
            }

            fields = field.Fields;
        }

        return true;
    }

    [GeneratedRegex(@"\[-?\d+\]")]
    private static partial Regex Index();
}

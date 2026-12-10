using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.RunChild;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>automations 2.39–2.41: one <c>automation_call</c> block of a scene.</summary>
internal sealed class CallNode(IAutomationRepository automations, IAutomationCalls calls)
{
    public async Task<NodeExecutionResult> RunAsync(
        Automation scene, GraphNode node, AutomationSignal signal, RunContext context, Guid runId, Guid? by, TimeSpan left,
        CancellationToken cancellationToken)
    {
        var config = node.Config!.Value.Deserialize<AutomationCallConfig>(FlowDefinition.Json)!;
        var name = node.Label ?? node.Id;

        // Checked before anything waits for the called one's turn: a scene is never called, so turns cannot go in a circle.
        if (await automations.FindAsync(config.AutomationId, cancellationToken) is not { Kind: AutomationKind.Automation } child)
        {
            return Failed(node, $"{name}: nie ma już tej automatyzacji.", null, config.AutomationId);
        }

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (config.Inputs is { ValueKind: JsonValueKind.Object } given)
        {
            var filled = NodeRenderer.Action(new FlowAction(FlowAction.McpTool, Args: given), context.Scope).Args!.Value;
            foreach (var property in filled.EnumerateObject())
            {
                inputs[property.Name] = property.Value;
            }
        }

        var ran = await calls.RunChildAsync(
            new RunChildCommand(child.Id, scene.Id, runId, inputs, by, signal.Depth + 1, signal.Satellite, left), cancellationToken);
        var data = new JsonObject
        {
            ["status"] = ran.Status.ToString(),
            ["result"] = JsonSerializer.SerializeToNode(ran.Outputs),
        };

        // The child's own history says what went wrong; the scene does not repeat it to whoever reads the scene's.
        var error = ran.Refusal is { } why ? $"{name}: {why}"
            : ran.Status is AutomationRunStatus.Succeeded or AutomationRunStatus.Skipped ? null
            : $"{name}: automatyzacja nie powiodła się.";
        if (error is null && !context.TryAdd(node.Id, data))
        {
            error = $"{name}: dane przebiegu przekraczają 64 KB.";
        }

        return error is not null
            ? Failed(node, error, ran.RunId, child.Id)
            : new NodeExecutionResult(node, ran.Status, $"Uruchomiono „{child.Name}”.", null, TimeSpan.Zero, GraphEdge.Out)
            {
                ChildRunId = ran.RunId,
                ChildAutomationId = child.Id,
            };
    }

    private static NodeExecutionResult Failed(GraphNode node, string error, Guid? runId, Guid childId) =>
        new(node, AutomationRunStatus.Failed, null, error, TimeSpan.Zero) { ChildRunId = runId, ChildAutomationId = childId };
}

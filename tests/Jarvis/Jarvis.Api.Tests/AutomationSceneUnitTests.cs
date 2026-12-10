using System.Text.Json;
using Jarvis.Application.Automations.RunManual;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Automations;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.39–2.43: scenes.</summary>
public sealed class AutomationSceneUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public void Dispose()
    {
        _world.Dispose();
        _cache.Dispose();
    }

    private static GraphNode Node(string id, string type, string config) => new(id, type, null, new GraphPosition(0, 0), JsonElement.Parse(config));

    private static GraphNode Manual(string id = "t") => Node(id, GraphNode.TriggerManual, """{"scope":"Household"}""");

    private static GraphNode Call(Guid id, string node = "c") => Node(node, GraphNode.AutomationCall, $$"""{"automationId":"{{id}}"}""");

    private static AutomationGraph Graph(params GraphNode[] nodes) =>
        new(2, nodes, [.. nodes.Skip(1).Select((n, i) => new GraphEdge($"e{i}", nodes[i].Id, GraphEdge.Out, n.Id))]);

    private Automation Add(Guid author, AutomationKind kind, AutomationGraph graph, bool needsApproval = false)
    {
        var automation = Automation.Create(EventScope.Household, _world.Home, author, AutomationWorld.Now);
        automation.DefineGraph(kind.ToString(), kind, graph, true, false, author, needsApproval, true, AutomationWorld.Now);
        _world.Automations.Add(automation);
        return automation;
    }

    private Automation Child(bool needsApproval = false) => Add(
        _world.Admin, AutomationKind.Automation,
        Graph(Manual(), Node("o", GraphNode.Output, """{"values":{"answer":42}}""")), needsApproval);

    private async Task<Jarvis.Application.Automations.AutomationRunResultView> RunAsync(Automation scene)
    {
        var time = new FixedTime(AutomationWorld.Now);
        var throttle = new AutomationThrottle(_cache, time);
        var handler = new RunManualHandler(
            _world.Access, _world.Ceilings, _world.Runner(throttle, time), throttle, _world.Jarvis(throttle, time), time);
        return (await handler.Handle(new RunManualCommand(_world.Admin, scene.Id, null), CancellationToken.None)).Value;
    }

    [Fact]
    public void Only_a_scene_calls_automations_and_it_may_have_several_triggers()
    {
        var graph = Graph(Manual(), Call(Guid.NewGuid()));
        Assert.Contains(GraphValidator.Validate(graph, AutomationKind.Automation), e => e.NodeId == "c");
        Assert.Empty(GraphValidator.Validate(graph, AutomationKind.Scene));

        var two = new AutomationGraph(
            2,
            [.. graph.Nodes, Node("s", GraphNode.TriggerSchedule, """{"scope":"Household","mode":"daily","time":"08:00"}"""), Call(Guid.NewGuid(), "d")],
            [.. graph.Edges, new GraphEdge("x", "s", GraphEdge.Out, "d")]);
        Assert.Empty(GraphValidator.Validate(two, AutomationKind.Scene));
    }

    [Fact]
    public async Task A_scene_cannot_be_saved_inside_a_scene()
    {
        var inner = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(Child().Id)));
        var saved = await _world.Saver().Handle(
            new SaveAutomationCommand(_world.Admin, null, "Household", _world.Home, "Outer", Graph(Manual(), Call(inner.Id)), false, "Scene"),
            CancellationToken.None);
        Assert.True(saved.IsFailed);
    }

    [Fact]
    public async Task A_members_scene_waits_for_an_admin()
    {
        var saved = await _world.Saver().Handle(
            new SaveAutomationCommand(_world.Member, null, "Household", _world.Home, "Evening", Graph(Manual(), Call(Child().Id)), false, "Scene"),
            CancellationToken.None);
        Assert.Equal(nameof(ApprovalStatus.Pending), saved.Value.ApprovalStatus);
    }

    [Fact]
    public async Task The_called_run_points_to_the_scenes_run()
    {
        var child = Child();
        var scene = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(child.Id)));

        var result = await RunAsync(scene);

        Assert.Equal(nameof(AutomationRunStatus.Succeeded), result.Status);
        var called = Assert.Single(_world.Automations.Runs, r => r.AutomationId == child.Id);
        Assert.Equal(result.RunId, called.ParentRunId);
        Assert.Equal("scene", called.TriggeredVia);
        Assert.Equal(called.Id, Assert.Single(result.Steps).ChildRunId);
    }

    [Fact]
    public async Task An_unapproved_automation_fails_its_block()
    {
        var child = Child(needsApproval: true);
        var scene = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(child.Id)));

        var result = await RunAsync(scene);

        Assert.Equal(nameof(AutomationRunStatus.Failed), result.Status);
        Assert.DoesNotContain(_world.Automations.Runs, r => r.AutomationId == child.Id);
    }
}

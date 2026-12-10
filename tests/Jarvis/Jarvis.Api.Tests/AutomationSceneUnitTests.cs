using System.Text.Json;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.ListAutomations;
using Jarvis.Application.Automations.EvaluateEvent;
using Jarvis.Application.Automations.RunChild;
using Jarvis.Application.Automations.RunManual;
using Jarvis.Application.Automations.RunScheduled;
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

    private Automation Add(
        Guid author, AutomationKind kind, AutomationGraph graph, bool needsApproval = false, bool allowMembers = true, bool authorOnly = false)
    {
        var automation = Automation.Create(EventScope.Household, _world.Home, author, AutomationWorld.Now);
        automation.DefineGraph(kind.ToString(), kind, graph, allowMembers, false, author, needsApproval, true, AutomationWorld.Now, authorOnly);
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
    public async Task A_called_automations_answer_feeds_a_condition_and_the_next_calls_parameters()
    {
        var first = Child();
        var second = Add(
            _world.Admin, AutomationKind.Automation,
            Graph(
                Node("t", GraphNode.TriggerManual, """{"scope":"Household","inputs":[{"name":"n","type":"number"}]}"""),
                Node("o", GraphNode.Output, """{"values":{"got":"{{input.n}}"}}""")));
        var scene = Add(_world.Admin, AutomationKind.Scene, new AutomationGraph(
            2,
            [
                Manual(), Call(first.Id),
                Node("if", GraphNode.Condition, """{"op":"and","rules":[{"field":"{{nodes.c.result.answer}}","cmp":"eq","value":42}]}"""),
                Node("d", GraphNode.AutomationCall, $$$"""{"automationId":"{{{second.Id}}}","inputs":{"n":"{{nodes.c.result.answer}}"}}"""),
            ],
            [new("1", "t", GraphEdge.Out, "c"), new("2", "c", GraphEdge.Out, "if"), new("3", "if", GraphEdge.True, "d")]));

        var result = await RunAsync(scene);

        Assert.Equal(nameof(AutomationRunStatus.Succeeded), result.Status);
        var run = Assert.Single(_world.Automations.Runs, r => r.AutomationId == second.Id);
        Assert.Equal("""{"got":42}""", run.OutputsJson);
    }

    [Fact]
    public async Task The_list_warns_of_a_deleted_child_and_of_changed_parameters()
    {
        var gone = Child();
        var changed = Child();
        var scene = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(gone.Id), Call(changed.Id, "d")));
        _world.Automations.Remove(gone);
        changed.DefineGraph(
            "Child", AutomationKind.Automation,
            Graph(
                Node("t", GraphNode.TriggerManual, """{"scope":"Household","inputs":[{"name":"n","type":"number"}]}"""),
                Node("o", GraphNode.Output, """{"values":{"answer":1}}""")),
            true, false, _world.Admin, false, true, AutomationWorld.Now);

        var listed = await new ListAutomationsHandler(_world.Automations, _world.Access, new FakeKnownTriggers())
            .Handle(new ListAutomationsQuery(_world.Admin, _world.Home), CancellationToken.None);

        var warnings = listed.Value.Single(v => v.Id == scene.Id).Warnings;
        Assert.Contains(warnings, w => w is { NodeId: "c", Kind: "missing_automation" });
        Assert.Contains(warnings, w => w is { NodeId: "d", Kind: "parameter", Field: "n" });
    }

    [Fact]
    public void Each_event_trigger_of_a_scene_is_checked_for_missing_fields()
    {
        var graph = new AutomationGraph(
            2,
            [
                Manual(),
                Node("e", GraphNode.TriggerEvent, """{"scope":"Household","source":"devices","eventType":"device.state","field":"humidity"}"""),
                Call(Guid.NewGuid()), Call(Guid.NewGuid(), "d"),
            ],
            [new("1", "t", GraphEdge.Out, "c"), new("2", "e", GraphEdge.Out, "d")]);
        KnownTrigger[] known = [new("devices", "device.state", null, "Sensor", null, [new EventField("temperature", "T", "number")])];

        var warning = Assert.Single(AutomationWarnings.Of(graph, known));
        Assert.Equal(("e", "humidity"), (warning.NodeId, warning.Field));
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

    private static AutomationGraph Branches(params (GraphNode Node, string? From)[] nodes) => new(
        2, [.. nodes.Select(n => n.Node)], [.. nodes.Where(n => n.From is not null).Select(n => new GraphEdge($"e_{n.Node.Id}", n.From!, GraphEdge.Out, n.Node.Id))]);

    private static RunChildCommand Command(Guid child, Guid scene, Guid by) =>
        new(child, scene, Guid.NewGuid(), new Dictionary<string, JsonElement>(), by, 0, false, TimeSpan.FromMinutes(1));

    [Fact]
    public async Task A_members_scene_cannot_run_a_child_that_only_admins_may_run()
    {
        var child = Add(_world.Admin, AutomationKind.Automation, Graph(Manual(), Node("o", GraphNode.Output, """{"values":{"answer":1}}""")), allowMembers: false);
        var scene = Add(_world.Member, AutomationKind.Scene, Graph(Manual(), Call(child.Id)));

        var result = await _world.RunChildAsync(Command(child.Id, scene.Id, _world.Member), CancellationToken.None);

        Assert.Equal(nameof(AutomationRunStatus.Failed), result.Status.ToString());
        Assert.Null(result.RunId);
        Assert.DoesNotContain(_world.Automations.Runs, r => r.AutomationId == child.Id);
    }

    [Fact]
    public async Task A_members_scene_runs_a_child_that_members_may_run()
    {
        var child = Add(_world.Admin, AutomationKind.Automation, Graph(Manual(), Node("o", GraphNode.Output, """{"values":{"answer":1}}""")));
        var scene = Add(_world.Member, AutomationKind.Scene, Graph(Manual(), Call(child.Id)));

        var result = await _world.RunChildAsync(Command(child.Id, scene.Id, _world.Member), CancellationToken.None);

        Assert.Equal(nameof(AutomationRunStatus.Succeeded), result.Status.ToString());
        Assert.Equal(child.Id, Assert.Single(_world.Automations.Runs, r => r.AutomationId == child.Id).AutomationId);
    }

    [Fact]
    public async Task An_author_only_child_is_not_run_by_a_scene_of_someone_else()
    {
        var child = Add(_world.Member, AutomationKind.Automation, Graph(Manual(), Node("o", GraphNode.Output, """{"values":{"answer":1}}""")), authorOnly: true);
        var scene = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(child.Id)));

        var result = await _world.RunChildAsync(Command(child.Id, scene.Id, _world.Admin), CancellationToken.None);

        Assert.Equal(nameof(AutomationRunStatus.Failed), result.Status.ToString());
        Assert.DoesNotContain(_world.Automations.Runs, r => r.AutomationId == child.Id);
    }

    [Fact]
    public async Task A_scene_cannot_run_a_scene_at_runtime()
    {
        var inner = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(Child().Id)));
        var outer = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(inner.Id)));

        var result = await _world.RunChildAsync(Command(inner.Id, outer.Id, _world.Admin), CancellationToken.None);

        Assert.Equal(nameof(AutomationRunStatus.Failed), result.Status.ToString());
        Assert.Null(result.RunId);
        Assert.DoesNotContain(_world.Automations.Runs, r => r.AutomationId == inner.Id);
    }

    [Fact]
    public async Task An_automation_cannot_be_saved_with_a_call_to_a_scene()
    {
        var scene = Add(_world.Admin, AutomationKind.Scene, Graph(Manual(), Call(Child().Id)));
        var saved = await _world.Saver().Handle(
            new SaveAutomationCommand(_world.Admin, null, "Household", _world.Home, "Plain", Graph(Manual(), Call(scene.Id)), false, "Automation"),
            CancellationToken.None);
        Assert.True(saved.IsFailed);
    }

    [Fact]
    public async Task An_event_fires_only_its_own_branch_of_a_scene()
    {
        var fromEvent = Child();
        var fromManual = Child();
        var scene = Add(_world.Admin, AutomationKind.Scene, Branches(
            (Node("e", GraphNode.TriggerEvent, JsonSerializer.Serialize(AutomationWorld.Temperature(), FlowDefinition.Json)), null),
            (Node("t", GraphNode.TriggerManual, """{"scope":"Household"}"""), null),
            (Call(fromEvent.Id, "ce"), "e"),
            (Call(fromManual.Id, "cm"), "t")));

        await _world.RunAsync(scene, _world.Signal());

        Assert.Single(_world.Automations.Runs, r => r.AutomationId == fromEvent.Id);
        Assert.DoesNotContain(_world.Automations.Runs, r => r.AutomationId == fromManual.Id);
    }

    [Fact]
    public async Task A_due_schedule_runs_only_its_own_branch_of_a_scene()
    {
        var fromSchedule = Child();
        var fromManual = Child();
        var scene = Add(_world.Admin, AutomationKind.Scene, Branches(
            (Node("s", GraphNode.TriggerSchedule, """{"scope":"Household","mode":"daily","time":"08:00"}"""), null),
            (Node("t", GraphNode.TriggerManual, """{"scope":"Household"}"""), null),
            (Call(fromSchedule.Id, "cs"), "s"),
            (Call(fromManual.Id, "cm"), "t")));
        scene.Reschedule(AutomationSchedules.Zone(null), AutomationWorld.Now.AddDays(-1));

        // The next 08:00 slot (house zone, 07:00 UTC) is due within 15 minutes of it (2.10), so the handler runs just after it.
        var time = new FixedTime(DateTimeOffset.Parse("2026-12-02T07:05:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var throttle = new AutomationThrottle(_cache, time);
        var result = await new RunScheduledHandler(
                _world.Automations, _world.Ceilings, _world.Schedules(time), _world.Runner(throttle, time), throttle, _world, time)
            .Handle(new RunScheduledCommand(scene.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(_world.Automations.Runs, r => r.AutomationId == fromSchedule.Id);
        Assert.DoesNotContain(_world.Automations.Runs, r => r.AutomationId == fromManual.Id);
    }
}

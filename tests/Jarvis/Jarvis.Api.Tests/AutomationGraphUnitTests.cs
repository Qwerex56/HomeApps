using System.Text.Json;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.2-2.4: the shape of a graph, the order it runs in, a partly failed run, and a stale save.</summary>
public sealed class AutomationGraphUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void A_flow_of_the_first_version_gives_a_valid_graph_with_the_same_actions()
    {
        var actions = new FlowActions([AutomationWorld.Set(), AutomationWorld.Notify(_world.Admin)], [AutomationWorld.Set("off")]);

        var graph = AutomationGraph.FromFlow(AutomationWorld.Temperature(), AutomationWorld.Cold(), actions);

        Assert.Empty(GraphValidator.Validate(graph));
        Assert.Equal(
            JsonSerializer.Serialize(actions, FlowDefinition.Json), JsonSerializer.Serialize(graph.Actions(), FlowDefinition.Json));
    }

    [Fact]
    public void Errors_name_the_node_to_blame()
    {
        var graph = AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([AutomationWorld.Set()], []));
        var broken = graph with { Nodes = [.. graph.Nodes.Select(n => n.Id == "then_1" ? n with { Config = JsonElement.Parse("""{"tool":""}""") } : n)] };

        var error = Assert.Single(GraphValidator.Validate(broken));

        Assert.Equal("then_1", error.NodeId);
    }

    [Fact]
    public void A_flow_needs_one_trigger_a_tree_without_loops_and_at_most_thirty_nodes()
    {
        var graph = AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([AutomationWorld.Set()], []));
        var trigger = graph.Nodes[0];
        var two = graph with { Nodes = [.. graph.Nodes, trigger with { Id = "second" }] };
        var twice = graph with { Edges = [.. graph.Edges, new GraphEdge("x", "trigger", GraphEdge.Out, "then_1")] };
        var loop = graph with
        {
            Nodes = [.. graph.Nodes, graph.Nodes[1] with { Id = "a" }, graph.Nodes[1] with { Id = "b" }],
            Edges = [.. graph.Edges, new GraphEdge("ab", "a", GraphEdge.Out, "b"), new GraphEdge("ba", "b", GraphEdge.Out, "a")],
        };
        var big = graph with { Nodes = [.. graph.Nodes, .. Enumerable.Range(0, 30).Select(i => graph.Nodes[1] with { Id = $"n{i}" })] };

        Assert.Equal("second", Assert.Single(GraphValidator.Validate(two)).NodeId);
        // A scene runs automations rather than tools (2.39); several triggers are fine there.
        var call = graph.Nodes[1] with { Type = GraphNode.AutomationCall, Config = System.Text.Json.JsonElement.Parse($$"""{"automationId":"{{Guid.NewGuid()}}"}""") };
        Assert.Empty(GraphValidator.Validate(two with { Nodes = [two.Nodes[0], call, two.Nodes[2]] }, AutomationKind.Scene));
        Assert.Contains(GraphValidator.Validate(twice), e => e.NodeId == "then_1");
        Assert.Contains(GraphValidator.Validate(loop), e => e.NodeId is "a" or "b");
        Assert.Single(GraphValidator.Validate(big));
    }

    [Fact]
    public void Siblings_run_in_the_order_of_their_position_then_id()
    {
        var graph = AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([AutomationWorld.Set("a"), AutomationWorld.Set("b"), AutomationWorld.Set("c")], []));
        var moved = graph with
        {
            Nodes = [.. graph.Nodes.Select(n => n.Id == "then_1" ? n with { Position = new GraphPosition(0, 500) } : n.Id == "then_3" ? n with { Position = new GraphPosition(0, 100) } : n.Id == "then_2" ? n with { Position = new GraphPosition(0, 100) } : n)],
        };

        Assert.Equal(["then_2", "then_3", "then_1"], moved.Levels()[0].Select(n => n.Id));
    }

    [Fact]
    public async Task A_failed_branch_stops_below_the_failed_block_and_the_error_names_it()
    {
        var flow = AutomationGraph.FromFlow(
            AutomationWorld.Temperature(), AutomationWorld.Cold(), new FlowActions([AutomationWorld.Set(), AutomationWorld.Notify(_world.Admin)], []));
        var notify = flow.Nodes.Single(n => n.Id == "then_2");
        var graph = flow with
        {
            Nodes = [.. flow.Nodes.Select(n => n.Id == "then_1" ? n with { Label = "Grzejnik" } : n),
                notify with { Id = "below_failed", Position = new GraphPosition(900, 300) },
                notify with { Id = "below_fine", Position = new GraphPosition(900, 400) }],
            Edges = [.. flow.Edges, new GraphEdge("x1", "then_1", GraphEdge.Out, "below_failed"), new GraphEdge("x2", "then_2", GraphEdge.Out, "below_fine")],
        };
        var automation = Define(graph);
        _world.Tools.Answer = _ => Task.FromResult(new Jarvis.Application.Abstractions.ToolOutcome("boom", true));

        await _world.RunAsync(automation, _world.Signal());

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.PartialFailure, run.Status);
        var steps = JsonSerializer.Deserialize<List<RunStepRecord>>(run.StepsJson!, FlowDefinition.Json)!;
        Assert.Equal(["condition", "then_1", "then_2", "below_fine"], steps.Select(s => s.NodeId));
        Assert.Equal(["Succeeded", "Failed", "Succeeded", "Succeeded"], steps.Select(s => s.Status));
        Assert.Contains("Grzejnik", run.Error);
        Assert.Contains("boom", run.Error);
        Assert.Equal(1, automation.ConsecutiveFailures);
    }

    [Fact]
    public async Task A_step_over_fifteen_seconds_fails_while_its_sibling_still_completes()
    {
        var clock = new ManualTime(AutomationWorld.Now);
        var automation = _world.Add(_world.Admin, AutomationWorld.Set(), AutomationWorld.Notify(_world.Admin));
        _world.Tools.Answer = async ct =>
        {
            clock.Advance(TimeSpan.FromSeconds(15));
            await Task.Delay(Timeout.Infinite, ct);
            return new Jarvis.Application.Abstractions.ToolOutcome("late", false);
        };

        await _world.RunAsync(automation, _world.Signal(), clock: clock);

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.PartialFailure, run.Status);
        Assert.Contains("then_1: Przekroczono limit czasu (15 s).", run.Error);
        var steps = JsonSerializer.Deserialize<List<RunStepRecord>>(run.StepsJson!, FlowDefinition.Json)!;
        Assert.Equal(["Succeeded", "Failed", "Succeeded"], steps.Select(s => s.Status));
    }

    [Fact]
    public async Task Once_sixty_seconds_have_gone_the_steps_left_fail_with_the_total_limit()
    {
        var clock = new ManualTime(AutomationWorld.Now);
        var automation = _world.Add(_world.Admin, AutomationWorld.Set(), AutomationWorld.Notify(_world.Admin));
        _world.Tools.Answer = _ =>
        {
            clock.Advance(TimeSpan.FromSeconds(61));
            return Task.FromResult(new Jarvis.Application.Abstractions.ToolOutcome("done", false));
        };

        await _world.RunAsync(automation, _world.Signal(), clock: clock);

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.PartialFailure, run.Status);
        Assert.Contains("then_2: przekroczono limit czasu (60 s).", run.Error);
    }

    [Fact]
    public async Task A_number_met_by_text_leaves_a_skipped_run_that_says_why_but_an_absent_field_leaves_none()
    {
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());
        automation.Ran(AutomationRunStatus.Failed, "e", AutomationWorld.Now);

        await _world.RunAsync(automation, _world.Signal("""{"humidity":50}"""));
        Assert.Empty(_world.Automations.Runs);

        await _world.RunAsync(automation, _world.Signal("""{"temperature":"cold"}"""));

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.Skipped, run.Status);
        var step = Assert.Single(JsonSerializer.Deserialize<List<RunStepRecord>>(run.StepsJson!, FlowDefinition.Json)!);
        Assert.Equal("nie: pole temperature lub wartość nie jest liczbą", step.Summary);
        Assert.Equal(1, automation.ConsecutiveFailures);
        Assert.Empty(_world.Sender.Sent);
        Assert.Empty(_world.Tools.Calls);
    }

    [Fact]
    public void A_graph_with_a_null_connection_or_no_action_is_refused_without_throwing()
    {
        var graph = AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([AutomationWorld.Set()], []));

        Assert.NotEmpty(GraphValidator.Validate(graph with { Edges = [.. graph.Edges, null!] }));
        Assert.NotEmpty(GraphValidator.Validate(graph with { Edges = [new GraphEdge("x", "", GraphEdge.Out, "then_1")] }));
        Assert.Contains(
            GraphValidator.Validate(graph with { Nodes = [graph.Nodes[0]], Edges = [] }), e => e.Message.Contains("action", StringComparison.Ordinal));
    }

    private Automation Define(AutomationGraph graph)
    {
        var automation = Automation.Create(EventScope.Household, _world.Home, _world.Admin, AutomationWorld.Now);
        automation.DefineGraph("x", AutomationKind.Automation, graph, true, false, _world.Admin, false, true, AutomationWorld.Now);
        _world.Automations.Add(automation);
        return automation;
    }

    [Fact]
    public async Task A_condition_that_says_no_for_want_of_a_number_tells_why_and_the_end_of_a_run_is_announced()
    {
        var other = Automation.Create(EventScope.Household, _world.Home, _world.Admin, AutomationWorld.Now);
        var anyway = new FlowCondition("or", [new FlowRule("temperature", "lt", JsonElement.Parse("19"))]);
        var graph = AutomationGraph.FromFlow(
            AutomationWorld.Temperature(), anyway, new FlowActions([AutomationWorld.Set()], [AutomationWorld.Notify(_world.Admin)]));
        other.DefineGraph("x", AutomationKind.Automation, graph, true, false, _world.Admin, false, true, AutomationWorld.Now);
        _world.Automations.Add(other);

        await _world.RunAsync(other, _world.Signal("""{"temperature":"cold"}"""));

        var run = Assert.Single(_world.Automations.Runs);
        var condition = JsonSerializer.Deserialize<List<RunStepRecord>>(run.StepsJson!, FlowDefinition.Json)![0];
        Assert.Equal("nie: pole temperature lub wartość nie jest liczbą", condition.Summary);
        var announced = Assert.IsType<Jarvis.Application.Events.RecordBusEvent.RecordBusEventCommand>(Assert.Single(_world.Sender.Sent));
        Assert.Equal("automation.run.completed", announced.Type);
        Assert.Equal(other.Id, announced.CorrelationAutomationId);
        Assert.Equal(1, announced.CorrelationDepth);
    }

    [Fact]
    public async Task A_save_made_on_a_stale_copy_is_refused_with_a_conflict()
    {
        var created = (await _world.Saver().Handle(Save(null, null), CancellationToken.None)).Value;

        var stale = await _world.Saver().Handle(Save(created.Id, created.UpdatedAt.AddMinutes(-1)), CancellationToken.None);
        var fresh = await _world.Saver().Handle(Save(created.Id, created.UpdatedAt), CancellationToken.None);

        Assert.Equal("concurrency.conflict", ((HomeApps.BuildingBlocks.Domain.Errors.AppError)stale.Errors[0]).Code);
        Assert.True(fresh.IsSuccess);
    }

    [Fact]
    public void A_step_keeps_at_most_one_kilobyte_of_summary_and_error()
    {
        var longText = new string('x', RunStepRecord.MaxSummaryLength + 500);

        var step = RunStepRecord.Of("then_1", "Failed", 5, longText, longText);

        Assert.Equal(1024, RunStepRecord.MaxSummaryLength);
        Assert.Equal(RunStepRecord.MaxSummaryLength, step.Summary!.Length);
        Assert.Equal(RunStepRecord.MaxSummaryLength, step.Error!.Length);
    }

    private SaveAutomationCommand Save(Guid? id, DateTimeOffset? expected) => new(
        _world.Admin, id, "Household", _world.Home, "a",
        AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([AutomationWorld.Notify(_world.Admin)], [])), false,
        ExpectedUpdatedAt: expected);
}

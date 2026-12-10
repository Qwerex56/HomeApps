using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.13-2.15, 2.19-2.25, 2.34: expressions, node results, the filter and output blocks.</summary>
public sealed class AutomationExpressionUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();

    public void Dispose() => _world.Dispose();

    private static ExpressionScope Scope(string json) =>
        new(JsonNode.Parse(json)!.AsObject(), TimeZoneInfo.Utc, AutomationWorld.Now);

    private static string Evaluate(string template, string json = """{"trigger":{"data":{"t":21.456,"name":" Salon ","a.b":1,"list":[{"n":"b","v":2},{"n":"a","v":5}]}}}""") =>
        ExpressionEvaluator.Evaluate(template, Scope(json)).GetRawText();

    [Theory]
    [InlineData("{{trigger.data.t}}", "21.456")]
    [InlineData("{{ trigger.data.t | round 1 | add 1 }}", "22.5")]
    [InlineData("T: {{trigger.data.t | round}}", "\"T: 21\"")]
    [InlineData("{{trigger.data.name | trim | upper}}", "\"SALON\"")]
    [InlineData("{{trigger.data.a.b}}", "1")]
    [InlineData("{{trigger.data.list[-1].n}}", "\"a\"")]
    [InlineData("{{trigger.data.list | sum}}", null)]
    [InlineData("{{trigger.data.list | pluck v | sum}}", "7")]
    [InlineData("{{trigger.data.list | sort n | pluck n | join \" | \"}}", "\"a | b\"")]
    [InlineData("{{trigger.data.missing | upper | default \"brak\"}}", "\"brak\"")]
    [InlineData("{{trigger.data.missing}}", null)]
    public void Expressions_keep_types_and_fail_on_what_is_missing(string template, string? expected)
    {
        if (expected is null)
        {
            Assert.Throws<ExpressionException>(() => Evaluate(template));
        }
        else
        {
            Assert.Equal(expected, Evaluate(template));
        }
    }

    [Theory]
    [InlineData("{{trigger.data.t | eval}}")]
    [InlineData("{{trigger.data.t | add x}}")]
    [InlineData("{{trigger.data.t + 1}}")]
    [InlineData("{{trigger.data.t")]
    [InlineData("{{nodes.later.result}}")]
    [InlineData("{{secrets.key}}")]
    public void A_wrong_expression_is_refused_at_save_with_its_node(string title)
    {
        var graph = Graph(("then_1", "notify", Notify(title)));

        Assert.Equal("then_1", Assert.Single(GraphValidator.Validate(graph)).NodeId);
    }

    [Fact]
    public void The_household_of_a_tool_cannot_come_from_data_and_an_output_needs_a_manual_trigger()
    {
        var household = Graph(("then_1", "mcp_tool", """{"tool":"x","args":{"household":"{{trigger.data.home}}"}}"""));
        var output = Graph(("o", "output", """{"values":{"a":"b"}}"""));

        Assert.Equal("then_1", Assert.Single(GraphValidator.Validate(household)).NodeId);
        Assert.Equal("o", Assert.Single(GraphValidator.Validate(output)).NodeId);
    }

    [Theory]
    [InlineData("startsWith", "\"Sal\"", true)]
    [InlineData("notContains", "\"on\"", false)]
    [InlineData("isEmpty", "\"\"", false)]
    [InlineData("inList", "\"kuchnia, salon\"", true)]
    [InlineData("inList", "[\"kuchnia\"]", false)]
    public void The_new_comparisons_work(string cmp, string value, bool holds)
    {
        var condition = new FlowCondition("and", [new FlowRule("room", cmp, JsonElement.Parse(value))]);

        Assert.True(FlowDefinition.IsValidCondition(condition));
        Assert.Equal(holds, FlowDefinition.Holds(condition, JsonElement.Parse("""{"room":"Salon"}""")));
    }

    [Fact]
    public async Task A_tool_result_goes_through_a_filter_into_the_next_blocks()
    {
        _world.Tools.Add("todo_list", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome(
            "ok", false, JsonElement.Parse("""{"items":[{"title":"a","done":false},{"title":"b","done":true}]}""")));
        var automation = Save(
            ("read", "mcp_tool", """{"tool":"todo_list"}"""),
            ("open", "filter", """{"list":"{{nodes.read.result.items}}","op":"and","rules":[{"field":"done","cmp":"eq","value":false}]}"""),
            ("tell", "notify", Notify("Zostało: {{nodes.open.count}}", _world.Admin)));

        await _world.RunAsync(automation, _world.Signal());

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.Succeeded, run.Status);
        Assert.Equal("Zostało: 1", Assert.Single(_world.Bus.Published.OfType<HomeApps.Contracts.Notifications.NotificationRequested>()).Title);
    }

    [Fact]
    public async Task A_missing_or_too_long_value_fails_the_block_and_sends_nothing()
    {
        var automation = Save(
            ("a", "notify", Notify("{{trigger.data.humidity}}", _world.Admin)),
            ("b", "notify", Notify("{{trigger.data.long}}", _world.Admin)));

        await _world.RunAsync(automation, _world.Signal($$"""{"long":"{{new string('x', 101)}}"}"""));

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.Failed, run.Status);
        Assert.Contains("trigger.data.humidity", run.Error, StringComparison.Ordinal);
        Assert.Empty(_world.Bus.Published.OfType<HomeApps.Contracts.Notifications.NotificationRequested>());
    }

    [Fact]
    public async Task A_result_over_64_KB_fails_its_block()
    {
        _world.Tools.Add("big_read", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome(new string('x', 70_000), false));
        var automation = Save(("read", "mcp_tool", """{"tool":"big_read"}"""));

        await _world.RunAsync(automation, _world.Signal());

        Assert.Contains("64 KB", Assert.Single(_world.Automations.Runs).Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_single_expression_argument_keeps_its_type_and_an_embedded_one_is_text()
    {
        _world.Tools.Add("set_target", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        var automation = Save(
            ("typed", "mcp_tool", """{"tool":"set_target","args":{"target":"{{trigger.data.t}}"}}"""),
            ("text", "mcp_tool", """{"tool":"set_target","args":{"label":"Cel {{trigger.data.t}}"}}"""));

        await _world.RunAsync(automation, _world.Signal("""{"t":21.5}"""));

        var typed = JsonDocument.Parse(_world.Tools.Calls.Single(c => c.Arguments!.Contains("target")).Arguments!);
        Assert.Equal(JsonValueKind.Number, typed.RootElement.GetProperty("target").ValueKind);
        Assert.Equal(21.5, typed.RootElement.GetProperty("target").GetDouble());
        var text = JsonDocument.Parse(_world.Tools.Calls.Single(c => c.Arguments!.Contains("label")).Arguments!);
        Assert.Equal("Cel 21.5", text.RootElement.GetProperty("label").GetString());
    }

    [Fact]
    public async Task A_missing_argument_field_fails_the_block_and_the_tool_is_not_called()
    {
        _world.Tools.Add("set_target", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        var automation = Save(("set", "mcp_tool", """{"tool":"set_target","args":{"target":"{{trigger.data.nope}}"}}"""));

        await _world.RunAsync(automation, _world.Signal());

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.Failed, run.Status);
        Assert.Contains("trigger.data.nope", run.Error, StringComparison.Ordinal);
        Assert.Empty(_world.Tools.Calls);
    }

    [Fact]
    public async Task A_default_fills_a_missing_argument_with_a_number()
    {
        _world.Tools.Add("set_target", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        var automation = Save(("set", "mcp_tool", """{"tool":"set_target","args":{"target":"{{trigger.data.nope | default 5}}"}}"""));

        await _world.RunAsync(automation, _world.Signal());

        Assert.Equal(AutomationRunStatus.Succeeded, Assert.Single(_world.Automations.Runs).Status);
        var args = JsonDocument.Parse(Assert.Single(_world.Tools.Calls).Arguments!);
        Assert.Equal(5, args.RootElement.GetProperty("target").GetInt32());
    }

    [Theory]
    [InlineData(2000, true)]
    [InlineData(2001, false)]
    public async Task A_tool_argument_stops_at_2000_characters(int length, bool sent)
    {
        _world.Tools.Add("set_target", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        var automation = Save(("set", "mcp_tool", """{"tool":"set_target","args":{"label":"{{trigger.data.long}}"}}"""));

        await _world.RunAsync(automation, _world.Signal($$"""{"long":"{{new string('x', length)}}"}"""));

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(sent ? AutomationRunStatus.Succeeded : AutomationRunStatus.Failed, run.Status);
        Assert.Equal(sent, _world.Tools.Calls.Count == 1);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public async Task A_notification_title_stops_at_100_characters(int length, bool sent)
    {
        var automation = Save(("a", "notify", Notify("{{trigger.data.long}}", _world.Admin)));

        await _world.RunAsync(automation, _world.Signal($$"""{"long":"{{new string('x', length)}}"}"""));

        Assert.Equal(sent ? AutomationRunStatus.Succeeded : AutomationRunStatus.Failed, Assert.Single(_world.Automations.Runs).Status);
        Assert.Equal(sent, _world.Bus.Published.OfType<HomeApps.Contracts.Notifications.NotificationRequested>().Any());
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public async Task A_notification_body_stops_at_500_characters(int length, bool sent)
    {
        var automation = Save(("a", "notify", JsonSerializer.Serialize(new FlowNotify([_world.Admin], "Tytuł", "{{trigger.data.long}}"), FlowDefinition.Json)));

        await _world.RunAsync(automation, _world.Signal($$"""{"long":"{{new string('x', length)}}"}"""));

        Assert.Equal(sent ? AutomationRunStatus.Succeeded : AutomationRunStatus.Failed, Assert.Single(_world.Automations.Runs).Status);
    }

    [Fact]
    public async Task Text_without_expressions_and_single_braces_is_sent_exactly_as_written()
    {
        var automation = Save(("a", "notify", Notify("Ustawienia {rozmiar} i {x}", _world.Admin)));

        await _world.RunAsync(automation, _world.Signal());

        Assert.Equal(AutomationRunStatus.Succeeded, Assert.Single(_world.Automations.Runs).Status);
        Assert.Equal("Ustawienia {rozmiar} i {x}", Assert.Single(_world.Bus.Published.OfType<HomeApps.Contracts.Notifications.NotificationRequested>()).Title);
    }

    [Theory]
    [InlineData("{{trigger.data.name | truncate abc}}")]
    [InlineData("{{trigger.data.t | upper 3}}")]
    public void A_function_with_a_wrong_argument_type_is_refused_at_save(string title)
    {
        var graph = Graph(("then_1", "notify", Notify(title)));

        Assert.Equal("then_1", Assert.Single(GraphValidator.Validate(graph)).NodeId);
    }

    [Fact]
    public void A_condition_with_more_than_ten_rules_is_refused_at_save()
    {
        var rules = Enumerable.Range(0, 11).Select(i => new FlowRule($"f{i}", "eq", JsonElement.Parse("1"))).ToArray();
        var graph = Graph(("if_1", "condition", JsonSerializer.Serialize(new FlowCondition("and", rules), FlowDefinition.Json)));

        Assert.Equal("if_1", Assert.Single(GraphValidator.Validate(graph)).NodeId);
    }

    [Fact]
    public void A_number_compared_with_text_holds_nothing_and_does_not_throw()
    {
        var condition = new FlowCondition("and", [new FlowRule("temperature", "lt", JsonElement.Parse("19"))]);

        Assert.False(FlowDefinition.Holds(condition, JsonElement.Parse("""{"temperature":"zimno"}""")));
    }

    [Fact]
    public async Task A_filter_over_500_input_items_fails_its_block()
    {
        _world.Tools.Add("todo_list", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome("ok", false, JsonSerializer.SerializeToElement(new { items = Enumerable.Range(0, 501).Select(i => new { done = false }) })));
        var automation = Save(
            ("read", "mcp_tool", """{"tool":"todo_list"}"""),
            ("open", "filter", """{"list":"{{nodes.read.result.items}}","op":"and","rules":[{"field":"done","cmp":"eq","value":false}]}"""));

        await _world.RunAsync(automation, _world.Signal());

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.PartialFailure, run.Status);
        Assert.Contains("500", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filter_keeps_500_input_items_and_never_stops_the_flow_when_nothing_matches()
    {
        _world.Tools.Add("todo_list", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome("ok", false, JsonSerializer.SerializeToElement(new { items = Enumerable.Range(0, 500).Select(i => new { done = true }) })));
        var automation = Save(
            ("read", "mcp_tool", """{"tool":"todo_list"}"""),
            ("open", "filter", """{"list":"{{nodes.read.result.items}}","op":"and","rules":[{"field":"done","cmp":"eq","value":false}]}"""),
            ("tell", "notify", Notify("Zostało: {{nodes.open.count}}", _world.Admin)));

        await _world.RunAsync(automation, _world.Signal());

        Assert.Equal(AutomationRunStatus.Succeeded, Assert.Single(_world.Automations.Runs).Status);
        Assert.Equal("Zostało: 0", Assert.Single(_world.Bus.Published.OfType<HomeApps.Contracts.Notifications.NotificationRequested>()).Title);
    }

    [Fact]
    public async Task A_filter_returns_at_most_100_items_and_the_history_says_it_was_cut()
    {
        _world.Tools.Add("todo_list", ToolSourceKind.HomeMix, readOnly: true, household: _world.Home);
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome("ok", false, JsonSerializer.SerializeToElement(new { items = Enumerable.Range(0, 150).Select(i => new { done = false }) })));
        var automation = Save(
            ("read", "mcp_tool", """{"tool":"todo_list"}"""),
            ("open", "filter", """{"list":"{{nodes.read.result.items}}","op":"and","rules":[{"field":"done","cmp":"eq","value":false}]}"""));

        await _world.RunAsync(automation, _world.Signal());

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(AutomationRunStatus.Succeeded, run.Status);
        Assert.Contains("100", run.Summary ?? run.Error ?? string.Empty, StringComparison.Ordinal);
    }

    private static string Notify(string title, Guid? user = null) =>
        JsonSerializer.Serialize(new FlowNotify([user ?? Guid.NewGuid()], title, "b"), FlowDefinition.Json);

    private static AutomationGraph Graph(params (string Id, string Type, string Config)[] nodes) => new(
        AutomationGraph.CurrentVersion,
        [
            new GraphNode("trigger", GraphNode.TriggerEvent, null, new GraphPosition(0, 0), JsonSerializer.SerializeToElement(AutomationWorld.Temperature(), FlowDefinition.Json)),
            .. nodes.Select((n, i) => new GraphNode(n.Id, n.Type, null, new GraphPosition(1, i), JsonElement.Parse(n.Config))),
        ],
        [.. nodes.Select(n => new GraphEdge($"e_{n.Id}", "trigger", GraphEdge.Out, n.Id))]);

    private Automation Save(params (string Id, string Type, string Config)[] nodes)
    {
        var graph = Graph(nodes);
        Assert.Empty(GraphValidator.Validate(graph));
        var automation = Automation.Create(Jarvis.Domain.Events.EventScope.Household, _world.Home, _world.Admin, AutomationWorld.Now);
        automation.DefineGraph("Flow", AutomationKind.Automation, graph, true, false, _world.Admin, false, true, AutomationWorld.Now);
        _world.Automations.Add(automation);
        return automation;
    }
}

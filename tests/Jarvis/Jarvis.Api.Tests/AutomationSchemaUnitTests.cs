using System.Text.Json;
using HomeApps.BuildingBlocks.Domain.Errors;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.SampleTool;
using Jarvis.Application.Events;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Api.Tests;

public sealed class AutomationSchemaUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();
    private readonly FakeCatalogSampleRepository _samples = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void A_sample_keeps_names_and_types_three_levels_deep_and_no_values()
    {
        var schema = SampleSchema.Of(JsonElement.Parse("""{"items":[{"title":"secret","owner":{"name":"Ola","address":{"city":"X"}}}],"count":2}"""));

        Assert.DoesNotContain("secret", schema.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("city", schema.GetRawText(), StringComparison.Ordinal);
        var items = SchemaFields.Of(schema.GetProperty("properties")).First(f => f.Name == "items");
        Assert.Equal("object", items.ItemType);
        Assert.Equal("name", items.Fields!.First(f => f.Name == "owner").Fields![0].Name);
    }

    [Fact]
    public async Task A_sample_is_taken_with_a_reading_tool_and_only_its_shape_is_kept()
    {
        _world.Tools.Add("todo_list", ToolSourceKind.Plugins, readOnly: true);
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome("""{"title":"mleko"}""", false));

        var result = await Sample("todo_list");

        Assert.True(result.IsSuccess);
        Assert.Equal(_world.Member, Assert.Single(_world.Tools.Calls).User);
        Assert.DoesNotContain("mleko", Assert.Single(_samples.Samples).OutputSchemaJson, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("todo_add", "jarvis.sample_mutating_forbidden")]
    [InlineData("nothing", "jarvis.tool_not_found")]
    public async Task A_changing_or_unknown_tool_is_not_sampled(string tool, string code)
    {
        _world.Tools.Add("todo_add", ToolSourceKind.Plugins);

        var result = await Sample(tool);

        Assert.Equal(code, Assert.IsType<AppError>(Assert.Single(result.Errors)).Code);
        Assert.Empty(_world.Tools.Calls);
    }

    [Fact]
    public async Task A_tool_that_fails_is_unreachable_and_nothing_is_kept()
    {
        _world.Tools.Add("todo_list", ToolSourceKind.Plugins, readOnly: true);
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome("no", true));

        var result = await Sample("todo_list");

        Assert.Equal("jarvis.tool_unreachable", Assert.IsType<AppError>(Assert.Single(result.Errors)).Code);
        Assert.Empty(_samples.Samples);
    }

    [Fact]
    public void A_field_that_is_gone_is_warned_about_at_its_block()
    {
        var device = Guid.NewGuid();
        var graph = AutomationGraph.FromFlow(
            new FlowTrigger("Household", "devices", "device.state", device, "humidity"),
            new FlowCondition("and", [new FlowRule("temperature", "lt", JsonElement.Parse("19")), new FlowRule("co2", "gt", JsonElement.Parse("1"))]),
            new FlowActions([], []));
        KnownTrigger[] known = [new("devices", "device.state", device, "salon", "2.0", [new EventField("temperature", "Temperatura", "number")])];

        var warnings = AutomationWarnings.Of(graph, known);

        Assert.Equal([("trigger", "humidity"), ("condition", "co2")], warnings.Select(w => (w.NodeId, w.Field)));
        Assert.Empty(AutomationWarnings.Of(graph, []));
    }

    [Fact]
    public void A_plugins_message_keeps_identifiers_and_only_the_described_fields()
    {
        var household = Guid.NewGuid();
        var message = JsonSerializer.SerializeToElement(new { householdId = household, title = "Mleko", note = "private", tags = new[] { new { name = "dom", x = 1 } } });
        var schema = JsonElement.Parse("""{"title":{"type":"string"},"tags":{"type":"array","items":{"type":"object","properties":{"name":{"type":"string"}}}}}""");

        var data = PluginEventTranslation.From("todo", "Todo.TaskAdded", message, AutomationWorld.Now, schema)!.DataJson!;

        Assert.Contains(household.ToString(), data, StringComparison.Ordinal);
        Assert.Contains("Mleko", data, StringComparison.Ordinal);
        Assert.Contains("""[{"name":"dom"}]""", data, StringComparison.Ordinal);
        Assert.DoesNotContain("private", data, StringComparison.Ordinal);
    }

    private Task<FluentResults.Result<SampleSchemaView>> Sample(string tool) =>
        new SampleToolHandler(_world.Access, _world.Tools, _world.Ceilings, _samples, new FixedTime(AutomationWorld.Now))
            .Handle(new SampleToolCommand(_world.Member, _world.Home, tool, null), CancellationToken.None);
}

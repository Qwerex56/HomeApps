using System.Text.Json;
using HomeApps.BuildingBlocks.Domain.Errors;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations.GetCatalog;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Application.Automations.ToggleAutomation;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.23, 2.26: a household automation reaches no other household, nobody's computer, nobody else's rights.</summary>
public sealed class AutomationScopeUnitTests : IDisposable
{
    private const string Task = "todo_add_task";

    private readonly AutomationWorld _world = new();

    public AutomationScopeUnitTests() => _world.Tools.Tools.Add(new AutomationTool(
        Task, Task, null, JsonElement.Parse("""{"type":"object","properties":{"title":{},"household":{}}}"""), false, false,
        "todo", ToolSourceKind.Plugins, null));

    public void Dispose() => _world.Dispose();

    [Theory]
    [InlineData("""{"household":"HOME","householdId":"OTHER"}""")]
    [InlineData("""{"householdId":"OTHER","household":"HOME"}""")]
    [InlineData("""{"household":"HOME","Household":"OTHER"}""")]
    [InlineData("""{"household":"HOME","household":"OTHER"}""")]
    [InlineData("""{"household":"HOME","household_id":"OTHER"}""")]
    [InlineData("""{"HouseholdId":"OTHER"}""")]
    [InlineData("""{"HOUSEHOLD":"OTHER"}""")]
    [InlineData("""{"household-id":"OTHER"}""")]
    [InlineData("""{"household":"Other home"}""")]
    [InlineData("""{"household":""}""")]
    [InlineData("""{"household":null}""")]
    [InlineData("""{"householdId":["OTHER"]}""")]
    public async System.Threading.Tasks.Task Another_household_cannot_be_smuggled_in_when_saving_or_running(string template)
    {
        var action = Action(template);

        var saved = await Save(_world.Admin, action);
        await _world.RunAsync(_world.Add(_world.Admin, action), _world.Signal());

        Assert.True(saved.IsFailed);
        Assert.Empty(_world.Tools.Calls);
        Assert.Empty(_world.Calls.Calls);
    }

    [Theory]
    [InlineData("""{"title":"t"}""")]
    [InlineData("""{"title":"t","HouseholdId":"HOME"}""")]
    [InlineData("""{"title":"t","HOUSEHOLD":"{HOME}"}""")]
    public async System.Threading.Tasks.Task The_tool_is_told_this_household_under_the_name_it_takes(string template)
    {
        await _world.RunAsync(_world.Add(_world.Admin, Action(template)), _world.Signal());

        var sent = JsonElement.Parse(Assert.Single(_world.Tools.Calls).Arguments!);
        Assert.Equal(["title", "household"], sent.EnumerateObject().Select(p => p.Name));
        Assert.Equal(_world.Home.ToString(), sent.GetProperty("household").GetString());
    }

    [Fact]
    public async System.Threading.Tasks.Task A_tool_on_a_persons_computer_is_neither_offered_saved_nor_run()
    {
        _world.Tools.Add("device_mac_open", ToolSourceKind.Devices);
        var action = new FlowAction(FlowAction.McpTool, "device_mac_open");
        var catalog = new GetCatalogHandler(_world.Access, _world.Tools, new FakeTriggerSources(), _world.Ceilings, new FakeCatalogSampleRepository(), _world.Automations);

        var offered = (await catalog.Handle(new GetCatalogQuery(_world.Admin, _world.Home), CancellationToken.None)).Value;
        var saved = await Save(_world.Admin, action);
        var asked = await Save(_world.Member, action);
        await _world.RunAsync(_world.Add(_world.Admin, action), _world.Signal());

        Assert.DoesNotContain(offered.Actions, a => a.Tool == "device_mac_open");
        Assert.True(saved.IsFailed);
        Assert.True(asked.IsFailed);
        Assert.Empty(_world.Tools.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async System.Threading.Tasks.Task A_member_cannot_switch_what_runs_with_someone_elses_rights(bool enabled)
    {
        var automation = _world.Add(_world.Member, AutomationWorld.Notify(_world.Member));
        Assert.True((await Save(_world.Admin, AutomationWorld.Notify(_world.Member), automation.Id)).IsSuccess);
        var handler = new ToggleAutomationHandler(_world.Access, _world.Schedules(), new FixedTime(AutomationWorld.Now));

        var member = await handler.Handle(new ToggleAutomationCommand(_world.Member, automation.Id, enabled), CancellationToken.None);
        var admin = await handler.Handle(new ToggleAutomationCommand(_world.Admin, automation.Id, enabled), CancellationToken.None);

        Assert.Equal("jarvis.forbidden", Assert.IsType<AppError>(Assert.Single(member.Errors)).Code);
        Assert.True(admin.IsSuccess);
    }

    private FlowAction Action(string template) => new(FlowAction.McpTool, Task, JsonElement.Parse(template
        .Replace("HOME", _world.Home.ToString(), StringComparison.Ordinal)
        .Replace("OTHER", Guid.NewGuid().ToString(), StringComparison.Ordinal)));

    private System.Threading.Tasks.Task<FluentResults.Result<Jarvis.Application.Automations.AutomationView>> Save(Guid user, FlowAction action, Guid? id = null) =>
        _world.Saver().Handle(
            new SaveAutomationCommand(user, id, "Household", _world.Home, "a", AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([action], [])), true),
            CancellationToken.None);
}

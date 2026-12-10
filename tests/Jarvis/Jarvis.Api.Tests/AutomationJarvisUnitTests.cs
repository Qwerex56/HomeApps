using System.Text.Json;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Jarvis.Domain.Settings;
using Jarvis.Infrastructure.Automations;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.16–2.18, 2.29, 2.30: the "Ask Jarvis" block.</summary>
public sealed class AutomationJarvisUnitTests : IDisposable
{
    private const string Sensor = "device_sensor_read";

    private readonly AutomationWorld _world = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly FixedTime _time = new(AutomationWorld.Now);

    public AutomationJarvisUnitTests()
    {
        _world.Tools.Add(Sensor, ToolSourceKind.Devices, readOnly: true, household: _world.Home);
        _world.Tools.Add("device_lock_set", ToolSourceKind.Devices, household: _world.Home);
        _world.Tools.Add(FlowJarvis.RunTool, ToolSourceKind.Core, readOnly: true);
    }

    public void Dispose()
    {
        _world.Dispose();
        _cache.Dispose();
    }

    [Fact]
    public async Task Only_reading_tools_and_the_chosen_ones_are_offered()
    {
        await RunAsync(new FlowJarvis("sprawdź", [AutomationWorld.Thermostat]));

        Assert.Equal([Sensor, AutomationWorld.Thermostat], _world.Brain.Requests.Single().Tools.Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_trial_offers_no_changing_tool()
    {
        await RunAsync(new FlowJarvis("sprawdź", [AutomationWorld.Thermostat]), dryRun: true);

        Assert.Equal([Sensor], _world.Brain.Requests.Single().Tools.Select(t => t.Name));
    }

    [Fact]
    public async Task A_tool_not_offered_is_not_called_and_a_household_named_by_the_model_is_replaced()
    {
        var foreign = Guid.NewGuid();
        _world.Brain.Answer = async (request, ct) =>
        {
            await request.Call("device_lock_set", "{}", ct);
            await request.Call(AutomationWorld.Thermostat, $$"""{"householdId":"{{foreign}}"}""", ct);
            return new BrainFinished("ok", "test", null, "Server");
        };

        await RunAsync(new FlowJarvis("ustaw", [AutomationWorld.Thermostat]));

        var call = Assert.Single(_world.Tools.Calls);
        Assert.Equal(AutomationWorld.Thermostat, call.Tool);
        Assert.DoesNotContain(foreign.ToString(), call.Arguments ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"decision":true,"reason":"zimno"}""", true)]
    [InlineData("```json\n{\"decision\":false,\"reason\":\"ok\"}\n```", true)]
    [InlineData("""{"decision":"yes","reason":"zimno"}""", false)]
    [InlineData("""{"decision":true}""", false)]
    [InlineData("tak", false)]
    public async Task An_answer_must_match_the_described_fields(string answer, bool fits)
    {
        _world.Brain.Answer = (_, _) => Task.FromResult(new BrainFinished(answer, "test", null, "Server"));

        var result = await RunAsync(new FlowJarvis("oceń", null, new Dictionary<string, string> { ["decision"] = "boolean", ["reason"] = "string" }));

        Assert.Equal(fits ? AutomationRunStatus.Succeeded : AutomationRunStatus.Failed, result.Status);
    }

    [Fact]
    public async Task The_daily_limit_fails_the_block_without_asking_and_does_not_count_against_the_automation()
    {
        _world.Usage.Limits = new AutomationJarvisLimits(1, 20, 30, null);

        await RunAsync(new FlowJarvis("a"));
        var result = await RunAsync(new FlowJarvis("a"));

        Assert.Single(_world.Brain.Requests);
        Assert.Equal(AutomationRunStatus.Failed, result.Status);
        Assert.True(result.OnlyDailyLimit);
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());
        for (var i = 0; i < Automation.FailureLimit; i++)
        {
            Assert.False(automation.Ran(result.Status, result.Error, AutomationWorld.Now, result.OnlyDailyLimit));
        }
    }

    [Fact]
    public async Task A_trial_uses_up_the_same_daily_limit_as_a_real_run()
    {
        _world.Usage.Limits = new AutomationJarvisLimits(1, 20, 30, null);

        var trial = await RunAsync(new FlowJarvis("a"), dryRun: true);
        var real = await RunAsync(new FlowJarvis("a"));

        Assert.Equal(AutomationRunStatus.Succeeded, trial.Status);
        Assert.Single(_world.Brain.Requests);
        Assert.Equal(AutomationRunStatus.Failed, real.Status);
        Assert.True(real.OnlyDailyLimit);
    }

    [Fact]
    public void Default_limits_are_50_per_household_and_20_per_account()
    {
        Assert.Equal(new AutomationJarvisLimits(50, 20, 30, null), AutomationJarvisLimits.Default);
    }

    [Fact]
    public async Task A_spent_budget_leaves_out_only_the_servers_model()
    {
        _world.Usage.Limits = new AutomationJarvisLimits(50, 20, 30, 0m);

        var result = await RunAsync(new FlowJarvis("a"));
        _world.Models = [new ResolvedModelTarget(ScopeKind.Household, "https://own.test/v1", "own", null, TimeSpan.FromSeconds(10), null, false), .. _world.Models];
        var own = await RunAsync(new FlowJarvis("a"));

        Assert.True(result.OnlyDailyLimit);
        Assert.Equal(AutomationRunStatus.Succeeded, own.Status);
        Assert.Equal(ScopeKind.Household, Assert.Single(_world.Brain.Requests.Single().Chain).Kind);
    }

    [Fact]
    public async Task A_members_flow_where_jarvis_may_change_something_waits_for_an_admin_and_needs_no_confirmation()
    {
        var reading = await SaveAsync(new FlowJarvis("a"));
        var changing = await SaveAsync(new FlowJarvis("a", [AutomationWorld.Thermostat]));
        var running = await SaveAsync(new FlowJarvis("a", [FlowJarvis.RunTool]));

        Assert.Equal("Approved", reading.Value.ApprovalStatus);
        Assert.Equal("Pending", changing.Value.ApprovalStatus);
        Assert.True(running.IsFailed);
    }

    [Fact]
    public void Another_list_of_tools_drops_the_confirmation()
    {
        var automation = Automation.Create(EventScope.Household, _world.Home, _world.Admin, AutomationWorld.Now);
        automation.DefineGraph("a", AutomationKind.Automation, Graph(new FlowJarvis("a")), true, false, _world.Admin, false, true, AutomationWorld.Now);

        Assert.False(automation.IsConfirmed(Graph(new FlowJarvis("a", [Sensor])).Actions()));
    }

    private static AutomationGraph Graph(FlowJarvis jarvis) => AutomationGraph.FromFlow(
        AutomationWorld.Temperature(), null, new FlowActions([new FlowAction(FlowAction.AskJarvis, Jarvis: jarvis)], []));

    private Task<FluentResults.Result<AutomationView>> SaveAsync(FlowJarvis jarvis) =>
        _world.Saver().Handle(
            new SaveAutomationCommand(_world.Member, null, "Household", _world.Home, "Jarvis", Graph(jarvis), false),
            CancellationToken.None);

    private async Task<GraphRunResult> RunAsync(FlowJarvis jarvis, bool dryRun = false)
    {
        var graph = Graph(jarvis);
        var automation = Automation.Create(EventScope.Household, _world.Home, _world.Admin, AutomationWorld.Now);
        automation.DefineGraph("a", AutomationKind.Automation, graph, true, false, _world.Admin, false, false, AutomationWorld.Now);
        var signal = _world.Signal();
        var executor = _world.Executor(new AutomationThrottle(_cache, _time), _time);
        return await executor.RunAsync(
            automation, graph, signal, _world.Ceilings.Set[_world.Home],
            RunContext.Start(signal, TimeZoneInfo.Utc, AutomationWorld.Now), CancellationToken.None, dryRun);
    }
}

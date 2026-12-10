using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.DryRun;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Infrastructure.Automations;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.35, 2.31: a trial reads for real, changes nothing and keeps nothing.</summary>
public sealed class AutomationDryRunUnitTests : IDisposable
{
    private const string Sensor = "device_sensor_read";

    private readonly AutomationWorld _world = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public AutomationDryRunUnitTests() => _world.Tools.Add(Sensor, ToolSourceKind.Devices, readOnly: true, household: _world.Home);

    public void Dispose()
    {
        _world.Dispose();
        _cache.Dispose();
    }

    [Fact]
    public async Task Reading_tools_run_as_the_editor_and_changing_actions_are_left_out()
    {
        var graph = AutomationGraph.FromFlow(
            AutomationWorld.Temperature(), AutomationWorld.Cold(),
            new FlowActions([new FlowAction(FlowAction.McpTool, Sensor), AutomationWorld.Set(), AutomationWorld.Notify(_world.Admin)], []));

        var result = await Handler().Handle(Command(_world.Admin, graph), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Succeeded", result.Value.Status);
        Assert.Equal(["Succeeded", "Succeeded", "SkippedDryRun", "SkippedDryRun"], result.Value.Steps.Select(s => s.Status));
        var call = Assert.Single(_world.Tools.Calls);
        Assert.Equal((_world.Admin, Sensor), (call.User, call.Tool));
        Assert.Empty(_world.Bus.Published);
    }

    [Fact]
    public async Task Someone_outside_the_household_learns_nothing()
    {
        var graph = AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([AutomationWorld.Set()], []));

        var result = await Handler().Handle(Command(Guid.NewGuid(), graph), CancellationToken.None);

        Assert.True(result.IsFailed);
        Assert.Empty(_world.Tools.Calls);
    }

    [Fact]
    public async Task The_sixth_dry_run_within_a_minute_is_refused_as_rate_limited()
    {
        var graph = AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([AutomationWorld.Set()], []));
        var handler = Handler();

        for (var i = 0; i < 5; i++)
        {
            Assert.True((await handler.Handle(Command(_world.Admin, graph), CancellationToken.None)).IsSuccess);
        }

        var refused = await handler.Handle(Command(_world.Admin, graph), CancellationToken.None);

        Assert.Equal("jarvis.rate_limited", Code(refused));
    }

    private static string Code(Result<AutomationRunResultView> result) => Assert.IsType<AppError>(Assert.Single(result.Errors)).Code;

    private DryRunCommand Command(Guid user, AutomationGraph graph) => new(
        user, null, _world.Home, "Household", null, graph, null,
        new Dictionary<string, JsonElement> { ["temperature"] = JsonElement.Parse("13") });

    private DryRunHandler Handler()
    {
        var time = new FixedTime(AutomationWorld.Now);
        var throttle = new AutomationThrottle(_cache, time);
        var executor = new GraphExecutor(
            new ActionExecutor(_world.Tools, _world.Webhooks, _world.Ceilings, _world.Roles, _world.Calls, throttle, _world.Bus, time), time);
        return new DryRunHandler(
            _world.Access, _world.Ceilings, _world.Runner(throttle, time), executor, _world.Schedules(time), throttle, _world.Sender, time);
    }
}

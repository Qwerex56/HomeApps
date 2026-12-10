using System.Globalization;
using System.Text.Json;
using HomeApps.Contracts.Households;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.RunManual;
using Jarvis.Application.Automations.RunScheduled;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Automations;
using Microsoft.Extensions.Caching.Memory;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.5–2.12: manual and scheduled triggers.</summary>
public sealed class AutomationTriggerUnitTests : IDisposable
{
    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    private readonly AutomationWorld _world = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly Guid _guest = Guid.NewGuid();

    public AutomationTriggerUnitTests() => _world.Roles.Set[(_world.Home, _guest)] = HouseholdRole.Guest;

    public void Dispose()
    {
        _cache.Dispose();
        _world.Dispose();
    }

    [Theory]
    [InlineData("2027-03-27T12:00:00Z", "2027-03-28T01:00:00Z")] // 02:30 does not exist: 03:00 local
    [InlineData("2027-10-30T12:00:00Z", "2027-10-31T00:30:00Z")] // 02:30 twice: the first
    [InlineData("2027-10-31T00:30:00Z", "2027-11-01T01:30:00Z")] // and only once that day
    public void A_daily_slot_happens_exactly_once_on_a_clock_change(string after, string expected)
    {
        var schedule = new ScheduleConfig("Household", ScheduleConfig.Daily, "02:30");

        Assert.Equal(At(expected), schedule.NextAfter(At(after), Warsaw));
    }

    [Fact]
    public void Only_the_latest_slot_missed_by_less_than_15_minutes_is_due()
    {
        var every = new ScheduleConfig("Household", ScheduleConfig.Interval, EveryMinutes: 5);
        var daily = new ScheduleConfig("Household", ScheduleConfig.Daily, "10:00");

        Assert.Equal(At("2026-12-01T12:00:00Z"), every.LatestDue(At("2026-12-01T08:00:00Z"), At("2026-12-01T12:02:00Z"), Warsaw));
        Assert.Null(daily.LatestDue(At("2026-12-01T09:00:00Z"), At("2026-12-01T09:15:00Z"), Warsaw));
        Assert.False(new ScheduleConfig("Household", ScheduleConfig.Interval, EveryMinutes: 4).IsValid());
    }

    [Fact]
    public async Task A_slot_runs_once_and_the_next_one_is_set()
    {
        var automation = Add(GraphNode.TriggerSchedule, new ScheduleConfig("Household", ScheduleConfig.Interval, EveryMinutes: 5));
        automation.Reschedule(Warsaw, AutomationWorld.Now.AddMinutes(-5));

        await RunScheduledAsync(automation);
        await RunScheduledAsync(automation);

        var run = Assert.Single(_world.Automations.Runs);
        Assert.Equal(ScheduleConfig.SlotId(automation.Id, AutomationWorld.Now), run.TriggerEventId);
        Assert.Equal("schedule", run.TriggeredVia);
        Assert.Equal(AutomationWorld.Now.AddMinutes(5), automation.NextRunAt);
    }

    [Theory]
    [InlineData(HouseholdRole.Member, true, false, true)]
    [InlineData(HouseholdRole.Member, false, false, false)]
    [InlineData(HouseholdRole.Guest, true, false, false)]
    [InlineData(HouseholdRole.Guest, true, true, true)]
    public async Task Members_and_guests_run_only_what_they_are_allowed_to(HouseholdRole role, bool members, bool guests, bool allowed)
    {
        var automation = Add(GraphNode.TriggerManual, new ManualTriggerConfig("Household"), members, guests);
        var user = role == HouseholdRole.Guest ? _guest : _world.Member;

        var result = await RunAsync(user, automation);

        Assert.Equal(allowed, result.IsSuccess);
        Assert.Equal(allowed ? 1 : 0, _world.Automations.Runs.Count(r => r.TriggeredByUserId == user));
    }

    [Fact]
    public async Task Parameters_get_their_defaults_and_a_required_or_unknown_one_is_refused()
    {
        var automation = Add(GraphNode.TriggerManual, new ManualTriggerConfig(
            "Household", [new ManualInputParam("room", "text"), new ManualInputParam("level", "number", Default: JsonElement.Parse("3"))]));

        Assert.True((await RunAsync(_world.Admin, automation)).IsFailed);
        Assert.True((await RunAsync(_world.Admin, automation, """{"room":"a","other":1}""")).IsFailed);
        Assert.True((await RunAsync(_world.Admin, automation, """{"room":1}""")).IsFailed);
        Assert.Equal("Succeeded", (await RunAsync(_world.Admin, automation, """{"room":"a"}""")).Value.Status);
    }

    [Fact]
    public async Task The_sixth_run_in_a_minute_is_refused_and_a_switched_off_one_does_not_run()
    {
        var automation = Add(GraphNode.TriggerManual, new ManualTriggerConfig("Household"));
        var throttle = new AutomationThrottle(_cache, new FixedTime(AutomationWorld.Now));
        for (var i = 0; i < 5; i++)
        {
            Assert.True((await RunAsync(_world.Admin, automation, throttle: throttle)).IsSuccess);
        }

        var sixth = await RunAsync(_world.Admin, automation, throttle: throttle);
        automation.SetEnabled(false, AutomationWorld.Now);
        var off = await RunAsync(_world.Admin, automation, throttle: throttle);

        Assert.Equal(AutomationErrors.RateLimited.Message, sixth.Errors[0].Message);
        Assert.Equal(AutomationErrors.AutomationDisabled.Message, off.Errors[0].Message);
    }

    [Fact]
    public async Task An_author_only_automation_is_run_by_its_author_alone()
    {
        var automation = Add(GraphNode.TriggerManual, new ManualTriggerConfig("Household"), true, true, authorOnly: true);

        Assert.False(automation.AllowMembersToRun || automation.AllowGuests);
        Assert.True((await RunAsync(_world.Member, automation)).IsFailed);
        Assert.True((await RunAsync(_guest, automation)).IsFailed);
        Assert.True((await RunAsync(_world.Admin, automation)).IsSuccess);
    }

    [Theory]
    [InlineData("""{"sub":"automation:1"}""", true)]
    [InlineData("""{"sub":"scene:1"}""", true)]
    [InlineData("""{"sub":"jarvis","note":"automation:1"}""", false)]
    [InlineData("automation:1", false)]
    public void Only_the_actors_subject_names_an_automation(string act, bool expected)
    {
        var principal = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("act", act)]));

        Assert.Equal(expected, Jarvis.Api.Gateway.Caller.ActsForAutomation(principal));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task A_satellite_run_does_not_reach_a_computer(bool satellite, int calls)
    {
        _world.Tools.Tools.Add(new Jarvis.Application.Abstractions.AutomationTool(
            "device_mac_open", "open", null, JsonElement.Parse("""{"type":"object"}"""), false, false, "device",
            Jarvis.Application.Gateway.ToolSourceKind.Devices, _world.Home, OnComputer: true));
        var time = new FixedTime(AutomationWorld.Now);
        var throttle = new AutomationThrottle(_cache, time);
        var automation = _world.Add(_world.Admin, new FlowAction(FlowAction.McpTool, "device_mac_open"));
        var graph = automation.Graph;
        var signal = _world.Signal() with { Satellite = satellite };

        await _world.Runner(throttle, time).ExecuteAsync(
            automation, graph, signal, _world.Ceilings.Set[_world.Home], null, null, CancellationToken.None);

        Assert.Equal(calls, _world.Tools.Calls.Count);
    }

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private Automation Add<T>(string type, T config, bool members = true, bool guests = false, bool authorOnly = false)
    {
        var graph = new AutomationGraph(
            AutomationGraph.CurrentVersion,
            [
                new GraphNode("t", type, null, new GraphPosition(0, 0), JsonSerializer.SerializeToElement(config, FlowDefinition.Json)),
                new GraphNode("n", FlowAction.Notification, null, new GraphPosition(1, 0), JsonSerializer.SerializeToElement(
                    new FlowNotify([_world.Admin], "t", "b"), FlowDefinition.Json)),
            ],
            [new GraphEdge("e", "t", GraphEdge.Out, "n")]);
        Assert.Empty(GraphValidator.Validate(graph));
        var automation = Automation.Create(EventScope.Household, _world.Home, _world.Admin, AutomationWorld.Now);
        automation.DefineGraph("Wieczór", AutomationKind.Automation, graph, members, guests, _world.Admin, false, true, AutomationWorld.Now, authorOnly);
        _world.Automations.Add(automation);
        return automation;
    }

    private Task<FluentResults.Result<AutomationRunResultView>> RunAsync(
        Guid user, Automation automation, string? inputs = null, AutomationThrottle? throttle = null)
    {
        var time = new FixedTime(AutomationWorld.Now);
        throttle ??= new AutomationThrottle(_cache, time);
        var given = inputs is null ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(inputs);
        return new RunManualHandler(_world.Access, _world.Ceilings, _world.Runner(throttle, time), throttle, _world.Jarvis(throttle, time), time)
            .Handle(new RunManualCommand(user, automation.Id, given), CancellationToken.None);
    }

    private Task<FluentResults.Result> RunScheduledAsync(Automation automation)
    {
        var time = new FixedTime(AutomationWorld.Now);
        var throttle = new AutomationThrottle(_cache, time);
        return new RunScheduledHandler(
                _world.Automations, _world.Ceilings, _world.Schedules(time), _world.Runner(throttle, time), throttle, new NoUnitOfWork(), time)
            .Handle(new RunScheduledCommand(automation.Id), CancellationToken.None);
    }

    private sealed class NoUnitOfWork : HomeApps.BuildingBlocks.Application.Abstractions.IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}

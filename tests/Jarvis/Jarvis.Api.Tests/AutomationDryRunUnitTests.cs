using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.Households;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.DryRun;
using Jarvis.Application.Automations.EvaluateGraph;
using Jarvis.Application.Events.ListBusEvents;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Automations;
using MediatR;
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
        // 2.35: nothing comes out of a trial: no run, bus event, notification or webhook.
        Assert.Empty(_world.Bus.Published);
        Assert.Empty(_world.Sender.Sent);
        Assert.Empty(_world.Webhooks.Posted);
        Assert.Empty(_world.Automations.Runs);
        // The real read stays in the audit log, as the person's and marked as a trial.
        var logged = Assert.Single(_world.Calls.Calls);
        Assert.Equal((_world.Admin, Sensor, "Próba"), (logged.UserId, logged.Tool, logged.AutomationName));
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

    [Fact]
    public async Task A_member_trying_an_approved_flow_reads_with_their_own_rights()
    {
        var saved = _world.Add(_world.Member, new FlowAction(FlowAction.McpTool, Sensor));
        saved.Define("Heating", AutomationWorld.Temperature(), null, new FlowActions([new FlowAction(FlowAction.McpTool, Sensor)], []), _world.Admin, false, true, AutomationWorld.Now);

        var result = await Handler().Handle(Command(_world.Member, saved.Graph) with { AutomationId = saved.Id }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(_world.Member, Assert.Single(_world.Tools.Calls).User);
        var logged = Assert.Single(_world.Calls.Calls);
        Assert.Equal((_world.Member, (Guid?)saved.Id, "Próba: Heating"), (logged.UserId, logged.AutomationId, logged.AutomationName));
    }

    [Fact]
    public async Task A_guest_and_a_member_who_did_not_write_it_are_forbidden()
    {
        var guest = Guid.NewGuid();
        _world.Roles.Set[(_world.Home, guest)] = HouseholdRole.Guest;
        var saved = _world.Add(_world.Admin, AutomationWorld.Set());

        var unsaved = await Handler().Handle(Command(guest, saved.Graph), CancellationToken.None);
        var others = await Handler().Handle(Command(_world.Member, saved.Graph) with { AutomationId = saved.Id }, CancellationToken.None);

        Assert.Equal("jarvis.forbidden", Code(unsaved));
        Assert.Equal("jarvis.forbidden", Code(others));
        Assert.Empty(_world.Tools.Calls);
    }

    [Fact]
    public async Task A_real_event_is_used_only_when_the_person_may_see_it()
    {
        var events = new FakeBusEventRepository();
        BusEvent Event(EventVisibility visibility) => BusEvent.Record(
            EventScope.Household, _world.Home, null, "devices", "device.state", "s", visibility, false, """{"temperature":13}""",
            AutomationWorld.Now, AutomationWorld.Now);
        var seen = Event(EventVisibility.Member);
        var hidden = Event(EventVisibility.Admin);
        events.Add(seen);
        events.Add(hidden);
        var graph = AutomationGraph.FromFlow(
            AutomationWorld.Temperature(), AutomationWorld.Cold(), new FlowActions([new FlowAction(FlowAction.McpTool, Sensor)], []));
        var handler = Handler(new BusEventsSender(events, _world.Roles));
        var command = Command(_world.Member, graph) with { Inputs = null };

        var found = await handler.Handle(command with { SampleEventId = seen.Id }, CancellationToken.None);
        var refused = await handler.Handle(command with { SampleEventId = hidden.Id }, CancellationToken.None);

        Assert.Equal("tak", found.Value.Steps[0].Summary);
        Assert.Equal("jarvis.invalid_automation", Code(refused));
    }

    private DryRunCommand Command(Guid user, AutomationGraph graph) => new(
        user, null, _world.Home, "Household", null, graph, null,
        new Dictionary<string, JsonElement> { ["temperature"] = JsonElement.Parse("13") });

    private DryRunHandler Handler(ISender? sender = null)
    {
        var time = new FixedTime(AutomationWorld.Now);
        var throttle = new AutomationThrottle(_cache, time);
        var executor = new GraphExecutor(
            new ActionExecutor(_world.Tools, _world.Webhooks, _world.Ceilings, _world.Roles, _world.Calls, throttle, _world.Bus, time), time);
        return new DryRunHandler(
            _world.Access, _world.Ceilings, _world.Runner(throttle, time), executor, _world.Schedules(time), throttle, sender ?? _world.Sender, time);
    }

    /// <summary>Answers the one query a trial sends, with the real handler of the bus history.</summary>
    private sealed class BusEventsSender(FakeBusEventRepository events, FakeHouseholdRoles roles) : ISender
    {
        public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            (TResponse)(object)await new ListBusEventsHandler(events, roles, new FixedTime(AutomationWorld.Now))
                .Handle((ListBusEventsQuery)(object)request, cancellationToken);

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}

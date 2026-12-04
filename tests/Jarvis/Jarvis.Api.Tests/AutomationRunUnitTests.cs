using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.20, 2.22, 2.23, 2.25, 2.28, 2.29: a run, from the event to the action log.</summary>
public sealed class AutomationRunUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_cold_reading_sets_the_thermostat_once_and_logs_the_call_as_the_automations()
    {
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());
        var signal = _world.Signal();

        await _world.RunAsync(automation, signal);
        await _world.RunAsync(automation, signal);

        var call = Assert.Single(_world.Tools.Calls);
        Assert.Equal((_world.Admin, AutomationWorld.Thermostat), (call.User, call.Tool));
        var logged = Assert.Single(_world.Calls.Calls);
        Assert.Null(logged.RunId);
        Assert.Equal(automation.Id, logged.AutomationId);
        Assert.Equal(_world.Home, logged.HouseholdId);
        Assert.Equal(AutomationRunStatus.Succeeded, Assert.Single(_world.Automations.Runs).Status);
        // 2.22: the new state is announced by the owner of the device, not by the automation.
        Assert.Empty(_world.Bus.Published);
    }

    [Fact]
    public async Task A_warm_reading_runs_nothing()
    {
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());

        await _world.RunAsync(automation, _world.Signal("""{"temperature":21}"""));

        Assert.Empty(_world.Tools.Calls);
        Assert.Empty(_world.Automations.Runs);
    }

    [Fact]
    public async Task The_household_switch_skips_changes_and_still_notifies()
    {
        _world.Ceilings.Set[_world.Home] = new HouseholdCeiling(false, true, true, true, true) { AutomationsCanChange = false };
        var automation = _world.Add(
            _world.Admin, AutomationWorld.Set(), new FlowAction(FlowAction.WebhookCall, Webhook: new FlowWebhook("https://example.test/h")),
            AutomationWorld.Notify(_world.Member));

        await _world.RunAsync(automation, _world.Signal());

        Assert.Empty(_world.Tools.Calls);
        Assert.Empty(_world.Webhooks.Posted);
        Assert.Single(_world.Bus.Published.OfType<NotificationRequested>());
        Assert.Equal(AutomationRunStatus.Skipped, Assert.Single(_world.Automations.Runs).Status);
    }

    [Fact]
    public async Task A_tool_source_the_household_does_not_allow_is_not_called()
    {
        _world.Ceilings.Set[_world.Home] = new HouseholdCeiling(true, false, true, true, false) { AutomationsCanChange = true };
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());

        await _world.RunAsync(automation, _world.Signal());

        Assert.Empty(_world.Tools.Calls);
        Assert.Equal(AutomationRunStatus.Skipped, Assert.Single(_world.Automations.Runs).Status);
    }

    [Fact]
    public async Task A_changing_core_tool_is_never_called()
    {
        _world.Tools.Add("households_leave", ToolSourceKind.Core);
        var automation = _world.Add(_world.Admin, new FlowAction(FlowAction.McpTool, "households_leave"));

        await _world.RunAsync(automation, _world.Signal());

        Assert.Empty(_world.Tools.Calls);
        Assert.Equal(AutomationRunStatus.Failed, Assert.Single(_world.Automations.Runs).Status);
    }

    [Theory]
    [InlineData(HouseholdRole.Member)]
    [InlineData(HouseholdRole.Guest)]
    [InlineData(null)]
    public async Task Lost_rights_refuse_the_run_switch_it_off_and_tell_the_admins(HouseholdRole? now)
    {
        var other = Guid.NewGuid();
        _world.Roles.Set[(_world.Home, other)] = HouseholdRole.Owner;
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());
        if (now is { } role)
        {
            _world.Roles.Set[(_world.Home, _world.Admin)] = role;
        }
        else
        {
            _world.Roles.Set.TryRemove((_world.Home, _world.Admin), out _);
        }

        await _world.RunAsync(automation, _world.Signal());

        Assert.False(automation.Enabled);
        Assert.Empty(_world.Tools.Calls);
        Assert.Equal(AutomationRunStatus.Rejected, Assert.Single(_world.Automations.Runs).Status);
        Assert.Equal([other], Assert.Single(_world.Bus.Published.OfType<NotificationRequested>()).UserIds);
    }

    [Fact]
    public async Task An_event_the_person_may_not_see_neither_runs_nor_changes_the_compared_value()
    {
        var trigger = AutomationWorld.Temperature() with { Field = "temperature", Edge = "changed" };
        var automation = _world.Add(_world.Member, trigger, null, AutomationWorld.Notify(_world.Member));

        await _world.RunAsync(automation, _world.Signal(visibility: "Admin"));

        Assert.Null(automation.LastTriggerStateJson);
        Assert.Empty(_world.Automations.Runs);
        Assert.True(automation.Enabled);
    }

    [Fact]
    public async Task Its_own_event_and_a_deep_chain_do_not_start_it()
    {
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());

        await _world.RunAsync(automation, _world.Signal() with { CorrelationAutomationId = automation.Id });
        await _world.RunAsync(automation, _world.Signal() with { Depth = 3 });

        Assert.Empty(_world.Automations.Runs);
        Assert.Empty(_world.Tools.Calls);
    }

    [Fact]
    public async Task The_fifth_failure_in_a_row_switches_it_off_and_tells_the_admins()
    {
        _world.Tools.Answer = _ => Task.FromResult(new ToolOutcome("no", true));
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());

        for (var i = 0; i < 5; i++)
        {
            // A throttle of its own each time: the cooldown is not what is tested here.
            using var cache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
            await _world.RunAsync(automation, _world.Signal(), new Jarvis.Infrastructure.Automations.AutomationThrottle(cache, TimeProvider.System));
        }

        Assert.False(automation.Enabled);
        Assert.True(automation.DisabledByFailures);
        Assert.Equal(5, _world.Automations.Runs.Count);
        Assert.Equal([_world.Admin], Assert.Single(_world.Bus.Published.OfType<NotificationRequested>()).UserIds);
    }

    [Fact]
    public async Task The_same_change_a_moment_later_is_skipped()
    {
        var automation = _world.Add(_world.Admin, AutomationWorld.Set());

        await _world.RunAsync(automation, _world.Signal());
        await _world.RunAsync(automation, _world.Signal());

        Assert.Single(_world.Tools.Calls);
        Assert.Equal(AutomationRunStatus.Skipped, _world.Automations.Runs[1].Status);
    }

    [Fact]
    public async Task A_notification_carries_the_tag_that_stops_a_loop()
    {
        var automation = _world.Add(_world.Admin, AutomationWorld.Notify(_world.Member, Guid.NewGuid()));

        await _world.RunAsync(automation, _world.Signal() with { Depth = 1 });

        var sent = Assert.Single(_world.Bus.Published.OfType<NotificationRequested>());
        Assert.Equal([_world.Member], sent.UserIds);
        Assert.Equal($"automation:{automation.Id}:2", sent.Tag);
    }

    [Fact]
    public async Task A_refused_webhook_fails_the_run()
    {
        _world.Webhooks.Error = "The receiver answered 500.";
        var automation = _world.Add(_world.Admin, new FlowAction(FlowAction.WebhookCall, Webhook: new FlowWebhook("https://example.test/h")));

        await _world.RunAsync(automation, _world.Signal());

        Assert.Single(_world.Webhooks.Posted);
        Assert.Equal(AutomationRunStatus.Failed, Assert.Single(_world.Automations.Runs).Status);
    }
}

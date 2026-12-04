using System.Text.Json;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Automations;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.18–2.29 (S5): the flow rules, the aggregate and the throttle, without a database.</summary>
public sealed class AutomationEngineUnitTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static JsonElement Json(string json) => JsonElement.Parse(json);

    private static FlowTrigger Trigger(string? edge, string? field = "presence") =>
        new("Household", "devices", "device.state", Field: field, Edge: edge);

    private static FlowAction Notify(params Guid[] users) => new(FlowAction.Notification, Notify: new FlowNotify(users, "t", "b"));

    private static FlowAction Tool(string name, string? args = null) => new(FlowAction.McpTool, name, args is null ? null : Json(args));

    // ---- 2.21: edge detection -------------------------------------------------------------------------------------

    [Fact]
    public void Trigger_without_a_field_fires_on_every_event_and_keeps_the_last_state()
    {
        var (fires, state) = FlowDefinition.Edge(Trigger(null, null), Json("""{"x":1}"""), "\"kept\"", false);

        Assert.True(fires);
        Assert.Equal("\"kept\"", state);
    }

    [Fact]
    public void Event_without_the_watched_field_does_not_fire_and_keeps_the_stored_state()
    {
        var (fires, state) = FlowDefinition.Edge(Trigger("roseTo"), Json("""{"other":true}"""), "false", true);

        Assert.False(fires);
        Assert.Equal("false", state);
    }

    [Theory]
    [InlineData("false", "true", true)]
    [InlineData("true", "false", true)]
    [InlineData("true", "true", false)]
    [InlineData(null, "true", true)]
    public void Changed_fires_on_a_value_different_from_the_previous_one(string? before, string now, bool fires)
    {
        Assert.Equal(fires, FlowDefinition.Edge(Trigger("changed"), Json($$"""{"presence":{{now}}}"""), before, true).Fires);
    }

    [Fact]
    public void Changed_without_a_previous_value_from_a_non_device_source_does_not_fire()
    {
        Assert.False(FlowDefinition.Edge(Trigger("changed"), Json("""{"presence":true}"""), null, false).Fires);
    }

    [Theory]
    [InlineData("false", "true", true)]
    [InlineData("true", "true", false)]
    [InlineData("true", "false", false)]
    [InlineData(null, "true", true)]
    public void Rose_to_fires_only_on_the_step_up_to_true_from_a_device(string? before, string now, bool fires)
    {
        Assert.Equal(fires, FlowDefinition.Edge(Trigger("roseTo"), Json($$"""{"presence":{{now}}}"""), before, true).Fires);
    }

    [Fact]
    public void Rose_to_without_a_previous_value_from_a_non_device_source_does_not_fire()
    {
        Assert.False(FlowDefinition.Edge(Trigger("roseTo"), Json("""{"presence":true}"""), null, false).Fires);
    }

    [Theory]
    [InlineData("true", "false", true)]
    [InlineData("false", "false", false)]
    [InlineData("false", "true", false)]
    [InlineData(null, "false", true)]
    public void Fell_to_fires_only_on_the_step_down_to_false_from_a_device(string? before, string now, bool fires)
    {
        Assert.Equal(fires, FlowDefinition.Edge(Trigger("fellTo"), Json($$"""{"presence":{{now}}}"""), before, true).Fires);
    }

    [Fact]
    public void Rose_to_on_a_number_fires_when_it_grows_and_returns_the_raw_state_for_the_next_event()
    {
        var first = FlowDefinition.Edge(Trigger("roseTo", "temperature"), Json("""{"temperature":13}"""), null, false);
        var second = FlowDefinition.Edge(Trigger("roseTo", "temperature"), Json("""{"temperature":20}"""), first.State, false);
        var third = FlowDefinition.Edge(Trigger("roseTo", "temperature"), Json("""{"temperature":18}"""), second.State, false);

        Assert.False(first.Fires);
        Assert.True(second.Fires);
        Assert.False(third.Fires);
        Assert.Equal("18", third.State);
    }

    [Fact]
    public void Automation_observes_the_new_state_even_when_the_edge_does_not_fire()
    {
        var automation = Automation.Create(EventScope.Household, Guid.NewGuid(), Me, DateTimeOffset.UnixEpoch);
        automation.Define("a", Trigger("roseTo"), null, new FlowActions([Notify(Me)], []), Me, false, false, DateTimeOffset.UnixEpoch);

        var (fires, state) = FlowDefinition.Edge(automation.Trigger, Json("""{"presence":true}"""), automation.LastTriggerStateJson, true);
        automation.Observe(state);

        Assert.True(fires);
        Assert.Equal("true", automation.LastTriggerStateJson);
    }

    // ---- 2.21: time window in the household's zone, [from, to) -----------------------------------------------

    [Theory]
    [InlineData("2026-12-01T21:00:00Z", true)]
    [InlineData("2026-12-01T20:59:00Z", false)]
    [InlineData("2026-12-01T04:00:00Z", true)]
    [InlineData("2026-12-01T05:00:00Z", false)]
    public void Overnight_window_starts_inclusive_and_ends_exclusive_in_the_zone(string at, bool inside)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

        Assert.Equal(inside, FlowDefinition.InWindow(new FlowTimeWindow("22:00", "06:00"), DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture), zone));
    }

    [Theory]
    [InlineData("2026-07-01T20:30:00Z", true)]
    [InlineData("2026-07-01T19:30:00Z", false)]
    public void Window_follows_summer_time_of_the_zone(string at, bool inside)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

        Assert.Equal(inside, FlowDefinition.InWindow(new FlowTimeWindow("22:00", "06:00"), DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture), zone));
    }

    [Theory]
    [InlineData("2026-12-01T06:59:00Z", false)]
    [InlineData("2026-12-01T07:00:00Z", true)]
    [InlineData("2026-12-01T15:59:59Z", true)]
    [InlineData("2026-12-01T16:00:00Z", false)]
    public void Daytime_window_is_inclusive_at_the_start_and_exclusive_at_the_end(string at, bool inside)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

        Assert.Equal(inside, FlowDefinition.InWindow(new FlowTimeWindow("08:00", "17:00"), DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture), zone));
    }

    [Fact]
    public void Account_automation_without_a_zone_evaluates_the_window_in_UTC()
    {
        // Account automations have no timezone source (ADR: "household/account IANA timezone"); the handler falls back to UTC.
        Assert.True(FlowDefinition.InWindow(new FlowTimeWindow("22:00", "06:00"), DateTimeOffset.Parse("2026-12-01T22:00:00Z", System.Globalization.CultureInfo.InvariantCulture), TimeZoneInfo.Utc));
        Assert.False(FlowDefinition.InWindow(new FlowTimeWindow("22:00", "06:00"), DateTimeOffset.Parse("2026-12-01T21:59:00Z", System.Globalization.CultureInfo.InvariantCulture), TimeZoneInfo.Utc));
    }

    [Fact]
    public void No_window_always_holds()
    {
        Assert.True(FlowDefinition.InWindow(null, DateTimeOffset.UnixEpoch, TimeZoneInfo.Utc));
    }

    // ---- 2.19: comparisons and joins -------------------------------------------------------------------------

    [Theory]
    [InlineData("lte", "19", true)]
    [InlineData("gte", "19", true)]
    [InlineData("gt", "19", false)]
    [InlineData("lt", "19", false)]
    public void Numbers_compare_at_the_boundary(string cmp, string value, bool holds)
    {
        var condition = new FlowCondition("and", [new FlowRule("temperature", cmp, Json(value))]);

        Assert.Equal(holds, FlowDefinition.Holds(condition, Json("""{"temperature":19}""")));
    }

    [Fact]
    public void Equality_ignores_case_and_contains_looks_into_arrays()
    {
        var eq = new FlowCondition("and", [new FlowRule("state", "eq", Json("\"on\""))]);
        var contains = new FlowCondition("and", [new FlowRule("tags", "contains", Json("\"kit\""))]);

        Assert.True(FlowDefinition.Holds(eq, Json("""{"state":"ON"}""")));
        Assert.True(FlowDefinition.Holds(contains, Json("""{"tags":["kit","salon"]}""")));
        Assert.False(FlowDefinition.Holds(contains, Json("""{"tags":["salon"]}""")));
    }

    [Fact]
    public void A_missing_field_never_holds_not_even_for_neq()
    {
        var neq = new FlowCondition("and", [new FlowRule("state", "neq", Json("\"on\""))]);

        Assert.False(FlowDefinition.Holds(neq, Json("""{"other":"off"}""")));
    }

    [Fact]
    public void Absent_condition_holds()
    {
        Assert.True(FlowDefinition.Holds(null, null));
    }

    // ---- 2.19, 2.24: well-formed flows ----------------------------------------------------------------------

    [Fact]
    public void A_well_formed_flow_is_valid()
    {
        var actions = new FlowActions([Tool("device_thermostat_set", """{"deviceId":"x"}"""), Notify(Me)], []);

        Assert.True(FlowDefinition.IsValid(Trigger("roseTo"), new FlowCondition("or", [new FlowRule("temperature", "lt", Json("19"))]), actions));
    }

    [Theory]
    [InlineData("bogus", "presence")]
    [InlineData("roseTo", null)]
    public void Unknown_edge_or_an_edge_without_a_field_is_invalid(string edge, string? field)
    {
        Assert.False(FlowDefinition.IsValid(Trigger(edge, field), null, new FlowActions([Notify(Me)], [])));
    }

    [Fact]
    public void Time_window_must_be_HH_mm()
    {
        var trigger = Trigger("any", null) with { TimeWindow = new FlowTimeWindow("25:00", "06:00") };

        Assert.False(FlowDefinition.IsValid(trigger, null, new FlowActions([Notify(Me)], [])));
    }

    [Fact]
    public void Else_branch_without_a_condition_is_invalid()
    {
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions([Notify(Me)], [Notify(Me)])));
    }

    [Fact]
    public void Condition_with_an_unknown_operator_or_no_rules_is_invalid()
    {
        var actions = new FlowActions([Notify(Me)], []);

        Assert.False(FlowDefinition.IsValid(Trigger("any", null), new FlowCondition("xor", [new FlowRule("a", "lt", Json("1"))]), actions));
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), new FlowCondition("and", []), actions));
    }

    [Fact]
    public void Tool_arguments_must_be_an_object()
    {
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions([Tool("device_thermostat_set", "[1]")], [])));
    }

    [Fact]
    public void A_flow_with_no_then_actions_or_more_than_ten_is_invalid()
    {
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions([], [])));
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions(Enumerable.Repeat(Notify(Me), 11).ToList(), [])));
    }

    [Fact]
    public void Notification_needs_a_recipient_and_a_title_and_webhook_needs_a_url()
    {
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions([new(FlowAction.Notification, Notify: new FlowNotify([], "t", "b"))], [])));
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions([new(FlowAction.Notification, Notify: new FlowNotify([Me], "", "b"))], [])));
        Assert.False(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions([new(FlowAction.WebhookCall, Webhook: new FlowWebhook(""))], [])));
        Assert.True(FlowDefinition.IsValid(Trigger("any", null), null, new FlowActions([new(FlowAction.WebhookCall, Webhook: new FlowWebhook("https://example.test/hook"))], [])));
    }

    // ---- 2.26: what a Member may create without an admin ----------------------------------------------------

    [Fact]
    public void Webhooks_count_as_self_only_for_a_member()
    {
        var actions = new FlowActions([new(FlowAction.WebhookCall, Webhook: new FlowWebhook("https://example.test/hook"))], []);

        Assert.True(FlowDefinition.IsSelfOnly(actions, Me, _ => false));
    }

    [Fact]
    public void A_notification_to_another_member_in_the_else_branch_is_not_self_only()
    {
        Assert.False(FlowDefinition.IsSelfOnly(new FlowActions([Notify(Me)], [Notify(Other)]), Me, _ => false));
    }

    [Fact]
    public void Account_tool_named_my_account_by_householdId_argument_is_self_only()
    {
        var actions = new FlowActions([Tool("notes_add", """{"householdId":"my account"}""")], []);

        Assert.True(FlowDefinition.IsSelfOnly(actions, Me, _ => true));
    }

    [Fact]
    public void Tool_naming_my_account_that_is_not_an_add_on_tool_is_not_self_only()
    {
        var actions = new FlowActions([Tool("device_thermostat_set", """{"household":"my account"}""")], []);

        Assert.False(FlowDefinition.IsSelfOnly(actions, Me, _ => false));
    }

    [Fact]
    public void Add_on_tool_for_the_household_is_not_self_only()
    {
        var actions = new FlowActions([Tool("notes_add", """{"household":"Dom"}""")], []);

        Assert.False(FlowDefinition.IsSelfOnly(actions, Me, _ => true));
    }

    // ---- 2.24: the confirmation is bound to the saved actions -----------------------------------------------

    [Fact]
    public void Changed_actions_are_no_longer_confirmed_until_confirmed_again()
    {
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Household, Guid.NewGuid(), Me, now);
        var first = new FlowActions([Tool("device_thermostat_set", """{"deviceId":"a"}""")], []);
        var second = new FlowActions([Tool("device_thermostat_set", """{"deviceId":"b"}""")], []);

        automation.Define("a", Trigger("any", null), null, first, Me, false, true, now);
        Assert.True(automation.IsConfirmed(first));

        automation.Define("a", Trigger("any", null), null, second, Me, false, false, now);
        Assert.False(automation.IsConfirmed(second));
    }

    // ---- 2.27, 2.28, 2.29: aggregate state ------------------------------------------------------------------

    [Fact]
    public void A_flow_that_needs_an_admin_is_switched_off_and_cannot_be_switched_on_by_its_author()
    {
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Household, Guid.NewGuid(), Me, now);

        automation.Define("a", Trigger("any", null), null, new FlowActions([Tool("device_thermostat_set")], []), Me, true, false, now);

        Assert.False(automation.Enabled);
        Assert.Equal(ApprovalStatus.Pending, automation.ApprovalStatus);
        Assert.True(automation.SetEnabled(true, now).IsFailed);
    }

    [Fact]
    public void A_self_only_member_flow_runs_at_once()
    {
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Household, Guid.NewGuid(), Me, now);

        automation.Define("a", Trigger("any", null), null, new FlowActions([Notify(Me)], []), Me, false, false, now);

        Assert.True(automation.Enabled);
        Assert.Equal(ApprovalStatus.Approved, automation.ApprovalStatus);
    }

    [Fact]
    public void A_save_that_needs_approval_resets_an_approved_flow_to_pending()
    {
        // The handler decides needsApproval; the aggregate applies it on every save (ADR S5: non-Admin PUT resets Pending).
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Household, Guid.NewGuid(), Me, now);
        automation.Define("a", Trigger("any", null), null, new FlowActions([Notify(Me)], []), Me, false, false, now);

        automation.Define("a", Trigger("any", null), null, new FlowActions([Tool("device_thermostat_set")], []), Me, true, false, now);

        Assert.Equal(ApprovalStatus.Pending, automation.ApprovalStatus);
        Assert.False(automation.Enabled);
    }

    [Fact]
    public void A_run_rejected_for_lost_rights_switches_the_flow_off_without_counting_failures()
    {
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Household, Guid.NewGuid(), Me, now);
        automation.Define("a", Trigger("any", null), null, new FlowActions([Notify(Me)], []), Me, false, false, now);

        var disabledByFailures = automation.Ran(AutomationRunStatus.Rejected, "lost role", now);

        Assert.False(disabledByFailures);
        Assert.False(automation.Enabled);
        Assert.False(automation.DisabledByFailures);
        Assert.Equal(0, automation.ConsecutiveFailures);
    }

    [Fact]
    public void A_success_in_between_resets_the_failure_count()
    {
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Account, null, Me, now);
        automation.Define("a", new FlowTrigger("Account", "accounts", "x"), null, new FlowActions([Notify(Me)], []), Me, false, false, now);

        for (var i = 0; i < 4; i++)
        {
            automation.Ran(AutomationRunStatus.Failed, "e", now);
        }

        automation.Ran(AutomationRunStatus.Succeeded, null, now);
        for (var i = 0; i < 4; i++)
        {
            automation.Ran(AutomationRunStatus.Failed, "e", now);
        }

        Assert.True(automation.Enabled);
        Assert.False(automation.DisabledByFailures);
    }

    [Fact]
    public void Error_text_of_a_run_is_kept_within_500_characters()
    {
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Account, null, Me, now);

        automation.Ran(AutomationRunStatus.Failed, new string('x', 900), now);

        Assert.Equal(500, automation.LastError!.Length);
    }

    [Fact]
    public void Changing_the_trigger_forgets_the_last_state_but_saving_the_same_trigger_keeps_it()
    {
        var now = DateTimeOffset.UnixEpoch;
        var automation = Automation.Create(EventScope.Household, Guid.NewGuid(), Me, now);
        automation.Define("a", Trigger("roseTo"), null, new FlowActions([Notify(Me)], []), Me, false, false, now);
        automation.Observe("true");

        automation.Define("renamed", Trigger("roseTo"), null, new FlowActions([Notify(Me)], []), Me, false, false, now);
        Assert.Equal("true", automation.LastTriggerStateJson);

        automation.Define("a", Trigger("fellTo"), null, new FlowActions([Notify(Me)], []), Me, false, false, now);
        Assert.Null(automation.LastTriggerStateJson);
    }

    // ---- 2.29: throttle, 5 runs a minute and 10 s between two changes of one target ----------------------------

    [Fact]
    public void An_automation_runs_at_most_five_times_a_minute()
    {
        var clock = new MovableTime(DateTimeOffset.UnixEpoch);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var throttle = new AutomationThrottle(cache, clock);
        var id = Guid.NewGuid();

        Assert.All(Enumerable.Range(0, 5), _ => Assert.True(throttle.TryRun(id)));
        Assert.False(throttle.TryRun(id));
        Assert.True(throttle.TryRun(Guid.NewGuid()));

        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.True(throttle.TryRun(id));
    }

    [Fact]
    public void The_same_target_cannot_be_changed_twice_within_ten_seconds_by_one_automation()
    {
        var clock = new MovableTime(DateTimeOffset.UnixEpoch);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var throttle = new AutomationThrottle(cache, clock);
        var id = Guid.NewGuid();

        Assert.True(throttle.TryChange(id, "device:lamp"));
        Assert.False(throttle.TryChange(id, "device:lamp"));
        Assert.True(throttle.TryChange(id, "device:heater"));
        Assert.True(throttle.TryChange(Guid.NewGuid(), "device:lamp"));

        clock.Advance(TimeSpan.FromSeconds(11));
        Assert.True(throttle.TryChange(id, "device:lamp"));
    }

    private sealed class MovableTime(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}

using System.Text.Json;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

public sealed class AutomationUnitTests
{
    private static readonly Guid Me = Guid.NewGuid();

    private static JsonElement Json(string json) => JsonElement.Parse(json);

    [Theory]
    [InlineData(null, "true", true)]
    [InlineData("false", "true", true)]
    [InlineData("true", "true", false)]
    public void RoseTo_fires_only_on_a_change(string? before, string now, bool fires)
    {
        var trigger = new FlowTrigger("Household", "devices", "device.state", Field: "presence", Edge: "roseTo");

        Assert.Equal(fires, FlowDefinition.Edge(trigger, Json($$"""{"presence":{{now}}}"""), before, true).Fires);
    }

    [Theory]
    [InlineData("2026-12-01T21:30:00Z", true)]
    [InlineData("2026-12-01T04:59:00Z", true)]
    [InlineData("2026-12-01T05:00:00Z", false)]
    [InlineData("2026-12-01T12:00:00Z", false)]
    public void Window_over_midnight_is_in_the_households_zone(string at, bool inside)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

        Assert.Equal(inside, FlowDefinition.InWindow(new FlowTimeWindow("22:00", "06:00"), DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture), zone));
    }

    [Theory]
    [InlineData("and", false)]
    [InlineData("or", true)]
    public void Condition_joins_rules(string op, bool holds)
    {
        var condition = new FlowCondition(op, [new FlowRule("temperature", "lt", Json("19")), new FlowRule("room", "contains", Json("\"kit\""))]);

        Assert.Equal(holds, FlowDefinition.Holds(condition, Json("""{"temperature":13,"room":"salon"}""")));
    }

    [Fact]
    public void Only_own_notification_account_tool_and_webhook_are_self_only()
    {
        var own = new FlowAction(FlowAction.Notification, Notify: new FlowNotify([Me], "t", "b"));
        var other = new FlowAction(FlowAction.Notification, Notify: new FlowNotify([Me, Guid.NewGuid()], "t", "b"));
        var account = new FlowAction(FlowAction.McpTool, "notes_add", Json("""{"household":"my account"}"""));
        var shared = new FlowAction(FlowAction.McpTool, "notes_add");

        Assert.True(FlowDefinition.IsSelfOnly(new FlowActions([own, account], []), Me, _ => true));
        Assert.False(FlowDefinition.IsSelfOnly(new FlowActions([other], []), Me, _ => true));
        Assert.False(FlowDefinition.IsSelfOnly(new FlowActions([own], [shared]), Me, _ => true));
        Assert.False(FlowDefinition.IsSelfOnly(new FlowActions([account], []), Me, _ => false));
    }

    [Fact]
    public void Five_failures_in_a_row_switch_an_automation_off()
    {
        var automation = Automation.Create(EventScope.Account, null, Me, DateTimeOffset.UnixEpoch);
        automation.Define(
            "a", new FlowTrigger("Account", "accounts", "x"), null,
            new FlowActions([new FlowAction(FlowAction.Notification, Notify: new FlowNotify([Me], "t", "b"))], []),
            Me, false, false, DateTimeOffset.UnixEpoch);

        for (var i = 0; i < 4; i++)
        {
            Assert.False(automation.Ran(AutomationRunStatus.Failed, "e", DateTimeOffset.UnixEpoch));
        }

        Assert.True(automation.Ran(AutomationRunStatus.Failed, "e", DateTimeOffset.UnixEpoch));
        Assert.False(automation.Enabled);
        Assert.True(automation.DisabledByFailures);
    }

    [Fact]
    public void The_automation_switch_stops_changes_whatever_JARVIS_is_set_to()
    {
        var source = new ToolSource("devices", "device", new Uri("http://devices.test/mcp"), ToolSourceKind.Devices);
        var off = new HouseholdCeiling(false, true, true, true, true);

        Assert.True(off.AllowsForAutomation(source, true));
        Assert.False(off.AllowsForAutomation(source, false));
        Assert.True((off with { AutomationsCanChange = true }).AllowsForAutomation(source, false));
    }
}

using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.Households;
using Jarvis.Application.Accounts.ForgetUser;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Actions.ListActionLog;
using Jarvis.Application.Automations.DisableAutomations;
using Jarvis.Application.Automations.GetCatalog;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Application.Automations.ToggleAutomation;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Jarvis.Domain.ToolCalls;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.18, 2.23, 2.24, 2.26, 2.28: the S5 use cases over fakes.</summary>
public sealed class AutomationUseCaseUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task An_admins_edit_of_a_members_own_automation_runs_as_the_admin()
    {
        var automation = _world.Add(_world.Member, AutomationWorld.Notify(_world.Member));

        var saved = (await Save(_world.Admin, automation.Id, AutomationWorld.Notify(_world.Member))).Value;

        Assert.Equal(_world.Admin, saved.EffectiveUserId);
        Assert.Equal("Approved", saved.ApprovalStatus);
    }

    [Fact]
    public async Task Saving_refuses_guests_outsiders_unconfirmed_never_allowed_and_inside_addresses()
    {
        var guest = Guid.NewGuid();
        _world.Roles.Set[(_world.Home, guest)] = HouseholdRole.Guest;
        _world.Tools.Add("households_leave", ToolSourceKind.Core);
        var inside = new FlowAction(FlowAction.WebhookCall, Webhook: new FlowWebhook("https://127.0.0.1/h"));

        Assert.Equal("jarvis.forbidden", Code(await Save(guest, null, AutomationWorld.Notify(guest))));
        Assert.Equal("households.not_found", Code(await Save(Guid.NewGuid(), null, AutomationWorld.Set())));
        Assert.Equal("jarvis.confirmation_required", Code(await Save(_world.Admin, null, AutomationWorld.Set())));
        Assert.Equal("jarvis.action_never_allowed", Code(await Save(_world.Admin, null, new FlowAction(FlowAction.McpTool, "households_leave"), true)));
        Assert.Equal("jarvis.invalid_webhook_url", Code(await Save(_world.Admin, null, inside, true)));
        Assert.Empty(_world.Automations.Items);
    }

    [Fact]
    public async Task Going_back_to_confirmed_actions_asks_again()
    {
        var id = (await Save(_world.Admin, null, AutomationWorld.Set(), true)).Value.Id;
        Assert.True((await Save(_world.Admin, id, AutomationWorld.Set())).IsSuccess);
        Assert.True((await Save(_world.Admin, id, AutomationWorld.Notify(_world.Admin))).IsSuccess);

        Assert.Equal("jarvis.confirmation_required", Code(await Save(_world.Admin, id, AutomationWorld.Set())));
    }

    [Fact]
    public async Task Oversized_arguments_are_refused()
    {
        var huge = new FlowAction(FlowAction.McpTool, AutomationWorld.Thermostat, JsonSerializer.SerializeToElement(new { value = new string('x', FlowDefinition.MaxJsonLength) }));

        Assert.Equal("jarvis.invalid_automation", Code(await Save(_world.Admin, null, huge, true)));
    }

    [Fact]
    public async Task Toggle_is_for_the_author_or_an_admin_and_not_for_a_waiting_one()
    {
        var id = (await Save(_world.Member, null, AutomationWorld.Set(), true)).Value.Id;
        var other = Guid.NewGuid();
        _world.Roles.Set[(_world.Home, other)] = HouseholdRole.Member;
        var handler = new ToggleAutomationHandler(_world.Access, _world.Schedules(), new FixedTime(AutomationWorld.Now));

        Assert.Equal("jarvis.awaiting_approval", Code(await handler.Handle(new ToggleAutomationCommand(_world.Member, id, true), CancellationToken.None)));
        Assert.Equal("jarvis.forbidden", Code(await handler.Handle(new ToggleAutomationCommand(other, id, false), CancellationToken.None)));
        Assert.Equal("jarvis.automation_not_found", Code(await handler.Handle(new ToggleAutomationCommand(Guid.NewGuid(), id, false), CancellationToken.None)));
        Assert.True((await handler.Handle(new ToggleAutomationCommand(_world.Admin, id, false), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task The_catalog_hides_changing_core_tools_other_households_and_admin_only_events()
    {
        _world.Tools.Add("households_leave", ToolSourceKind.Core);
        _world.Tools.Add("device_other_set", ToolSourceKind.Devices, household: Guid.NewGuid());
        _world.Tools.Add("notes_add", ToolSourceKind.HomeMix);
        var sources = new FakeTriggerSources();
        sources.Devices.Add(new DeviceTriggers(Guid.NewGuid(), "Station", [new EventField("temperature", "T", "number")], ["button"]));
        sources.Addons.Add(new AddonEventType("notes", "Notes", "Household", "added", "Added", []));
        sources.Addons.Add(new AddonEventType("diary", "Diary", "User", "written", "Written", []));
        var handler = new GetCatalogHandler(_world.Access, _world.Tools, sources, _world.Ceilings, new FakeCatalogSampleRepository(), _world.Automations);

        var member = (await handler.Handle(new GetCatalogQuery(_world.Member, _world.Home), CancellationToken.None)).Value;
        var admin = (await handler.Handle(new GetCatalogQuery(_world.Admin, _world.Home), CancellationToken.None)).Value;
        var account = (await handler.Handle(new GetCatalogQuery(_world.Member, null), CancellationToken.None)).Value;

        Assert.Equal([AutomationWorld.Thermostat, "notes_add"], member.Actions.Select(a => a.Tool));
        Assert.Contains(member.Triggers, t => t.EventType == "device.state");
        Assert.Contains(member.Triggers, t => t.Source == "notes");
        Assert.DoesNotContain(member.Triggers, t => t.Source == "diary" || t.EventType == "invite.created");
        Assert.Contains(admin.Triggers, t => t.EventType == "invite.created");
        Assert.Equal(["notes_add"], account.Actions.Select(a => a.Tool));
        Assert.Contains(account.Triggers, t => t.Source == "diary");
    }

    [Fact]
    public async Task The_action_log_is_refused_to_guests_and_shows_automation_calls_to_admins_only()
    {
        var time = new FixedTime(AutomationWorld.Now);
        _world.Calls.Add(ToolCall.RecordForAutomation(_world.Admin, _world.Home, Guid.NewGuid(), "a", "t", null, "ok", false, false, time));
        _world.Calls.Add(ToolCall.Record(Guid.NewGuid(), _world.Admin, "private", null, "ok", false, false, time, _world.Home));
        var other = Guid.NewGuid();
        _world.Roles.Set[(_world.Home, other)] = HouseholdRole.Admin;
        var handler = new ListActionLogHandler(_world.Calls, _world.Roles, time);

        Assert.Equal("jarvis.forbidden", Code(await handler.Handle(new ListActionLogQuery(Guid.NewGuid(), _world.Home, null), CancellationToken.None)));
        Assert.Empty((await handler.Handle(new ListActionLogQuery(_world.Member, _world.Home, null), CancellationToken.None)).Value);
        Assert.Equal("t", Assert.Single((await handler.Handle(new ListActionLogQuery(other, _world.Home, null), CancellationToken.None)).Value).Tool);
    }

    [Fact]
    public async Task Removing_a_persons_add_on_stops_what_uses_it_on_their_account_only()
    {
        var own = _world.Add(_world.Member, new FlowAction(FlowAction.McpTool, "notes_add", JsonElement.Parse("""{"household":"my account"}""")));
        var shared = _world.Add(_world.Member, new FlowAction(FlowAction.McpTool, "notes_add"));

        await Disable(new DisableAutomationsCommand("gone", UserId: _world.Member, AddonId: "notes"));

        Assert.False(own.Enabled);
        Assert.True(shared.Enabled);
    }

    [Fact]
    public async Task A_removed_device_stops_only_what_names_it()
    {
        var device = Guid.NewGuid();
        var watching = _world.Add(_world.Admin, AutomationWorld.Temperature() with { DeviceId = device }, null, AutomationWorld.Set());
        var other = _world.Add(_world.Admin, AutomationWorld.Set());

        await Disable(new DisableAutomationsCommand("gone", HouseholdId: _world.Home, DeviceId: device));

        Assert.False(watching.Enabled);
        Assert.True(other.Enabled);
    }

    [Fact]
    public async Task Forgetting_a_person_removes_their_account_automations_and_zone_and_stops_the_household_ones()
    {
        var household = _world.Add(_world.Member, AutomationWorld.Notify(_world.Member));
        var account = Automation.Create(EventScope.Account, null, _world.Member, AutomationWorld.Now);
        _world.Automations.Add(account);
        _world.Automations.AddTimeZone(AccountTimeZone.Of(_world.Member, "Asia/Tokyo"));
        var handler = new ForgetUserHandler(
            new FakeRunRepository(), new DecideHandlerTests.NoConversations(), new FakePreApprovedToolStore(), new FakeBusEventRepository(),
            new FakeEventWebhookRepository(), _world.Automations, new FixedTime(AutomationWorld.Now), new NoScopedModels(), new FakeCatalogSampleRepository());

        await handler.Handle(new ForgetUserCommand(_world.Member), CancellationToken.None);

        Assert.Equal([household], _world.Automations.Items);
        Assert.False(household.Enabled);
        Assert.Empty(_world.Automations.Zones);
    }

    private Task<Result<Jarvis.Application.Automations.AutomationView>> Save(Guid user, Guid? id, FlowAction action, bool confirm = false) =>
        _world.Saver().Handle(
            new SaveAutomationCommand(user, id, "Household", _world.Home, "a", AutomationGraph.FromFlow(AutomationWorld.Temperature(), null, new FlowActions([action], [])), confirm),
            CancellationToken.None);

    private Task<Result> Disable(DisableAutomationsCommand command) =>
        new DisableAutomationsHandler(_world.Automations, new FixedTime(AutomationWorld.Now)).Handle(command, CancellationToken.None);

    private static string Code(IResultBase result) => Assert.IsType<AppError>(Assert.Single(result.Errors)).Code;
}

using HomeApps.Contracts.Events;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Automations.DecideApproval;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.27, 2.28: a Member's household automation waits for an admin.</summary>
public sealed class AutomationApprovalUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_members_household_automation_waits_and_asks_the_admins()
    {
        var saved = await SaveByMember();

        Assert.Equal(("Pending", false), (saved.ApprovalStatus, saved.Enabled));
        var request = Assert.Single(_world.Bus.Published.OfType<AutomationApprovalRequested>());
        Assert.Equal((saved.Id, _world.Home, "Ala"), (request.AutomationId, request.HouseholdId, request.AuthorName));
        Assert.Equal(_world.Admin, Assert.Single(request.AdminUserIds));
        Assert.Contains(_world.Admin, Assert.Single(_world.Bus.Published.OfType<NotificationRequested>()).UserIds);
    }

    [Fact]
    public async Task Approved_it_runs_as_the_admin_and_is_refused_once_they_lose_the_role()
    {
        var id = (await SaveByMember()).Id;

        var decided = (await Decide(_world.Admin, id, true)).Value;

        Assert.Equal(("Approved", true, _world.Admin), (decided.ApprovalStatus, decided.Enabled, decided.EffectiveUserId));
        Assert.True(Assert.Single(_world.Bus.Published.OfType<AutomationApprovalDecided>()).Approved);

        _world.Roles.Set[(_world.Home, _world.Admin)] = HouseholdRole.Member;
        var automation = _world.Automations.Items.Single();
        await _world.RunAsync(automation, _world.Signal());

        Assert.Equal(AutomationRunStatus.Rejected, Assert.Single(_world.Automations.Runs).Status);
        Assert.False(automation.Enabled);
    }

    [Fact]
    public async Task Rejected_it_stays_off_and_the_author_hears_why()
    {
        var id = (await SaveByMember()).Id;

        var decided = (await Decide(_world.Admin, id, false, "za ciepło")).Value;

        Assert.Equal(("Rejected", false, "za ciepło"), (decided.ApprovalStatus, decided.Enabled, decided.ApprovalReason));
        Assert.Contains(_world.Bus.Published.OfType<NotificationRequested>(), n => n.UserIds.SequenceEqual([_world.Member]));
        Assert.Equal("jarvis.not_pending_approval", Code(await Decide(_world.Admin, id, true)));
    }

    [Fact]
    public async Task Only_an_admin_decides_and_not_on_an_older_card()
    {
        var id = (await SaveByMember()).Id;

        Assert.Equal("jarvis.forbidden", Code(await Decide(_world.Member, id, true)));
        Assert.Equal("jarvis.automation_not_found", Code(await Decide(Guid.NewGuid(), id, true)));
        Assert.Equal("jarvis.not_pending_approval",
            Code(await Decide(_world.Admin, id, true, submittedAt: AutomationWorld.Now.AddMinutes(-1))));
        Assert.Equal(ApprovalStatus.Pending, _world.Automations.Items.Single().ApprovalStatus);
    }

    [Fact]
    public async Task The_request_names_its_save_exactly_even_below_the_databases_precision()
    {
        var automation = _world.Add(_world.Member, AutomationWorld.Set());
        var fine = AutomationWorld.Now.AddTicks(1234567);
        automation.Define("a", AutomationWorld.Temperature(), AutomationWorld.Cold(), automation.Actions, _world.Member, true, true, fine);

        Assert.False(automation.ChangedSince(automation.UpdatedAt));
        Assert.False(automation.ChangedSince(fine));
        Assert.True(automation.ChangedSince(fine.AddMilliseconds(-1)));
        Assert.Equal("jarvis.not_pending_approval",
            Code(await Decide(_world.Admin, automation.Id, true, submittedAt: AutomationWorld.Now)));
        Assert.True((await Decide(_world.Admin, automation.Id, true, submittedAt: automation.UpdatedAt)).IsSuccess);
    }

    [Fact]
    public async Task My_account_stays_out_of_flows_an_admin_approves_or_someone_else_wrote()
    {
        _world.Tools.Add("notes_add", ToolSourceKind.HomeMix);
        var mine = new FlowAction(FlowAction.McpTool, "notes_add", System.Text.Json.JsonElement.Parse("""{"household":"my account"}"""));

        var mixed = await Save(_world.Member, null, mine, AutomationWorld.Set());
        Assert.Equal("jarvis.forbidden", Code(mixed));
        var own = (await Save(_world.Member, null, mine)).Value;
        Assert.Equal("jarvis.forbidden", Code(await Save(_world.Admin, own.Id, mine)));
        Assert.True((await Save(_world.Admin, null, mine, AutomationWorld.Set())).IsSuccess);

        var borrowed = _world.Add(_world.Member, mine);
        borrowed.Define("a", AutomationWorld.Temperature(), AutomationWorld.Cold(), borrowed.Actions, _world.Admin, false, true, AutomationWorld.Now);
        await _world.RunAsync(borrowed, _world.Signal());

        Assert.Equal(AutomationRunStatus.Failed, Assert.Single(_world.Automations.Runs).Status);
        Assert.Empty(_world.Calls.Calls);
    }

    [Fact]
    public async Task A_long_flow_is_summarised_up_to_the_chats_limit_and_says_when_it_is_cut()
    {
        var long1 = new FlowAction(FlowAction.McpTool, AutomationWorld.Thermostat,
            System.Text.Json.JsonSerializer.SerializeToElement(new { value = new string('x', 3800) }));

        await Save(_world.Member, null, long1);

        var summary = Assert.Single(_world.Bus.Published.OfType<AutomationApprovalRequested>()).Summary;
        Assert.Equal(3600, summary.Length);
        Assert.EndsWith("(całość w panelu Automatyzacje)", summary, StringComparison.Ordinal);
        Assert.True(Assert.Single(_world.Bus.Published.OfType<NotificationRequested>()).Body.Length <= 500);
    }

    private Task<FluentResults.Result<Application.Automations.AutomationView>> Save(Guid user, Guid? id, params FlowAction[] actions) =>
        _world.Saver().Handle(
            new SaveAutomationCommand(
                user, id, "Household", _world.Home, "Heating",
                AutomationGraph.FromFlow(AutomationWorld.Temperature(), AutomationWorld.Cold(), new FlowActions(actions, [])), true),
            CancellationToken.None);

    private async Task<Application.Automations.AutomationView> SaveByMember() => (await _world.Saver().Handle(
        new SaveAutomationCommand(
            _world.Member, null, "Household", _world.Home, "Heating",
            AutomationGraph.FromFlow(AutomationWorld.Temperature(), AutomationWorld.Cold(), new FlowActions([AutomationWorld.Set()], [])), true),
        CancellationToken.None)).Value;

    private Task<FluentResults.Result<Application.Automations.AutomationView>> Decide(
        Guid user, Guid id, bool approve, string? reason = null, DateTimeOffset? submittedAt = null) =>
        new DecideApprovalHandler(_world.Access, _world.Schedules(), _world.Bus, new FixedTime(AutomationWorld.Now))
            .Handle(new DecideApprovalCommand(user, id, approve, reason, SeenAt: submittedAt), CancellationToken.None);

    private static string Code(FluentResults.Result<Application.Automations.AutomationView> result) =>
        ((HomeApps.BuildingBlocks.Domain.Errors.AppError)result.Errors[0]).Code;
}

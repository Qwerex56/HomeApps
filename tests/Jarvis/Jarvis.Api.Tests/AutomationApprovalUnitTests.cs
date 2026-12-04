using HomeApps.Contracts.Events;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Automations.DecideApproval;
using Jarvis.Application.Automations.SaveAutomation;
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

    private async Task<Application.Automations.AutomationView> SaveByMember() => (await _world.Saver().Handle(
        new SaveAutomationCommand(
            _world.Member, null, "Household", _world.Home, "Heating", AutomationWorld.Temperature(), AutomationWorld.Cold(),
            [AutomationWorld.Set()], [], true),
        CancellationToken.None)).Value;

    private Task<FluentResults.Result<Application.Automations.AutomationView>> Decide(
        Guid user, Guid id, bool approve, string? reason = null, DateTimeOffset? submittedAt = null) =>
        new DecideApprovalHandler(_world.Access, _world.Bus, new FixedTime(AutomationWorld.Now))
            .Handle(new DecideApprovalCommand(user, id, approve, reason, SubmittedAt: submittedAt), CancellationToken.None);

    private static string Code(FluentResults.Result<Application.Automations.AutomationView> result) =>
        ((HomeApps.BuildingBlocks.Domain.Errors.AppError)result.Errors[0]).Code;
}

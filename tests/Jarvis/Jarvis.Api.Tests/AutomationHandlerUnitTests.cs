using System.Globalization;
using HomeApps.Contracts.Households;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.RememberTimeZone;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.21, 2.27: the account's time zone, and whose rights an edited automation runs with.</summary>
public sealed class AutomationHandlerUnitTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T12:00:00Z", CultureInfo.InvariantCulture);
    private static readonly Guid Home = Guid.NewGuid();
    private static readonly Guid Member = Guid.NewGuid();
    private static readonly Guid Admin = Guid.NewGuid();

    [Fact]
    public async Task The_accounts_time_zone_is_remembered_and_a_silent_sender_keeps_it()
    {
        var automations = new FakeAutomationRepository();
        var handler = new RememberTimeZoneHandler(automations, new FixedTime(Now));

        await handler.Handle(new RememberTimeZoneCommand(Member, "America/New_York"), CancellationToken.None);
        await handler.Handle(new RememberTimeZoneCommand(Member, "Asia/Tokyo"), CancellationToken.None);
        await handler.Handle(new RememberTimeZoneCommand(Member, null), CancellationToken.None);

        Assert.Equal("Asia/Tokyo", Assert.Single(automations.Zones).TimeZone);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_members_edit_never_keeps_the_approving_admins_rights(bool selfOnly)
    {
        var automations = new FakeAutomationRepository();
        var roles = new FakeHouseholdRoles();
        roles.Set[(Home, Member)] = HouseholdRole.Member;
        roles.Set[(Home, Admin)] = HouseholdRole.Admin;
        var handler = new SaveAutomationHandler(
            automations, new AutomationAccess(automations, roles), null!, roles, null!, new FakeBus(),
            new AutomationSchedules(automations, new FakeCeilings(), new FixedTime(Now)), new FixedTime(Now));
        var shared = Notify(Member, Admin);

        var created = (await handler.Handle(Save(Member, null, shared), CancellationToken.None)).Value;
        var approved = (await handler.Handle(Save(Admin, created.Id, shared), CancellationToken.None)).Value;
        Assert.Equal(Admin, approved.EffectiveUserId);

        var edited = (await handler.Handle(Save(Member, created.Id, selfOnly ? Notify(Member) : shared), CancellationToken.None)).Value;

        Assert.Equal(Member, edited.EffectiveUserId);
        Assert.Equal(selfOnly ? "Approved" : "Pending", edited.ApprovalStatus);
        Assert.Equal(selfOnly, edited.Enabled);
    }

    private static FlowAction Notify(params Guid[] users) => new(FlowAction.Notification, Notify: new FlowNotify(users, "t", "b"));

    private static SaveAutomationCommand Save(Guid user, Guid? id, FlowAction action) => new(
        user, id, nameof(EventScope.Household), Home, "a",
        AutomationGraph.FromFlow(new FlowTrigger("Household", "households", "member.joined"), null, new FlowActions([action], [])), false);
}

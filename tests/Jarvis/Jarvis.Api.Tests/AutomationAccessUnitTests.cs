using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.Households;
using Jarvis.Application.Automations;
using Jarvis.Application.Automations.FindManual;
using Jarvis.Application.Automations.ListAutomations;
using Jarvis.Application.Automations.ListRuns;
using Jarvis.Application.Automations.SaveAutomation;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.7, 2.8, 2.32, 2.36: who finds, lists, saves and reads the runs of a manual automation.</summary>
public sealed class AutomationAccessUnitTests : IDisposable
{
    private readonly AutomationWorld _world = new();
    private readonly Guid _other = Guid.NewGuid();
    private readonly Guid _guest = Guid.NewGuid();

    public AutomationAccessUnitTests()
    {
        _world.Roles.Set[(_world.Home, _other)] = HouseholdRole.Member;
        _world.Roles.Set[(_world.Home, _guest)] = HouseholdRole.Guest;
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_member_saving_a_self_only_manual_automation_keeps_it_to_himself_and_cannot_set_guests()
    {
        var saved = await Save(_world.Member, "Mój", [_world.Member], allowMembers: true, allowGuests: true);

        var automation = _world.Automations.Items.Single();
        Assert.True(saved.IsSuccess);
        Assert.True(automation.AuthorOnlyRun);
        Assert.False(automation.AllowMembersToRun);
        Assert.False(automation.AllowGuests);
    }

    [Fact]
    public async Task An_admin_sets_guests_and_members_and_they_are_kept()
    {
        var saved = await Save(_world.Admin, "Wieczór", [_world.Admin], allowMembers: false, allowGuests: true);

        var automation = _world.Automations.Items.Single();
        Assert.True(saved.IsSuccess);
        Assert.False(automation.AuthorOnlyRun);
        Assert.False(automation.AllowMembersToRun);
        Assert.True(automation.AllowGuests);
    }

    [Fact]
    public async Task Another_member_cannot_find_a_self_only_automation_to_run_and_the_author_can()
    {
        await Save(_world.Member, "Mój", [_world.Member], allowMembers: true, allowGuests: false);
        var id = _world.Automations.Items.Single().Id;

        Assert.Equal("jarvis.forbidden", Code(await Find(_other, name: "Mój")));
        Assert.Equal("jarvis.forbidden", Code(await Find(_other, id: id)));
        Assert.Equal(id, (await Find(_world.Member, name: "Mój")).Value.Id);
    }

    [Fact]
    public async Task Another_member_cannot_find_an_unapproved_member_automation_to_run()
    {
        // Needs an admin (the action reaches someone else): switched off until approved, so only its author may run it.
        await Save(_world.Member, "Czekający", [_world.Admin], allowMembers: true, allowGuests: false);
        var id = _world.Automations.Items.Single().Id;

        Assert.Equal(ApprovalStatus.Pending, _world.Automations.Items.Single().ApprovalStatus);
        Assert.Equal("jarvis.forbidden", Code(await Find(_other, id: id)));
    }

    [Fact]
    public async Task A_guest_finds_a_manual_automation_only_when_it_is_marked_for_guests()
    {
        var closed = Manual(_world.Admin, "Zamknięty", allowMembers: true, allowGuests: false);
        var open = Manual(_world.Admin, "Otwarty", allowMembers: true, allowGuests: true);

        Assert.Equal("jarvis.forbidden", Code(await Find(_guest, id: closed.Id)));
        Assert.Equal(open.Id, (await Find(_guest, id: open.Id)).Value.Id);
    }

    [Fact]
    public async Task A_stranger_and_an_unknown_id_are_not_found_and_an_ambiguous_name_asks_for_an_id()
    {
        var first = Manual(_world.Admin, "Wieczór", allowMembers: true, allowGuests: false);
        Manual(_world.Admin, "Wieczór", allowMembers: true, allowGuests: false);
        var stranger = Guid.NewGuid();

        Assert.Equal("jarvis.automation_not_found", Code(await Find(stranger, id: first.Id)));
        Assert.Equal("jarvis.automation_not_found", Code(await Find(_world.Admin, id: Guid.NewGuid())));
        Assert.Equal("jarvis.invalid_inputs", Code(await Find(_world.Admin, name: "Wieczór")));
    }

    [Fact]
    public async Task A_guest_lists_only_the_automations_marked_for_guests()
    {
        Manual(_world.Admin, "Zamknięty", allowMembers: true, allowGuests: false);
        var open = Manual(_world.Admin, "Otwarty", allowMembers: true, allowGuests: true);

        var listed = await new ListAutomationsHandler(_world.Automations, _world.Access)
            .Handle(new ListAutomationsQuery(_guest, _world.Home), CancellationToken.None);

        Assert.Equal([open.Id], listed.Value.Select(v => v.Id));
    }

    [Fact]
    public void A_member_who_only_runs_it_sees_the_trigger_and_no_last_error()
    {
        var automation = Manual(_world.Admin, "Wieczór", allowMembers: true, allowGuests: false);

        var view = AutomationView.Of(automation, _other, HouseholdRole.Member, null);

        Assert.False(view.CanEdit);
        Assert.Single(view.Graph.Nodes);
        Assert.Equal(GraphNode.TriggerManual, view.Graph.Nodes[0].Type);
        Assert.Null(view.LastError);
    }

    [Fact]
    public async Task A_guest_reads_no_history_and_a_member_who_only_runs_it_reads_it_without_the_summaries()
    {
        var automation = Manual(_world.Admin, "Wieczór", allowMembers: true, allowGuests: true);
        _world.Automations.Runs.Add(AutomationRun.Record(
            automation.Id, Guid.NewGuid(), AutomationRunStatus.Succeeded, "Szczegóły", null, AutomationWorld.Now, AutomationWorld.Now,
            null, _world.Admin, "jarvis"));
        var handler = new ListRunsHandler(_world.Access, _world.Automations);

        Assert.Equal("jarvis.forbidden", Code(await handler.Handle(new ListRunsQuery(_guest, automation.Id, null), CancellationToken.None)));
        var seen = (await handler.Handle(new ListRunsQuery(_other, automation.Id, null), CancellationToken.None)).Value;
        Assert.Null(Assert.Single(seen).Summary);
        var admin = (await handler.Handle(new ListRunsQuery(_world.Admin, automation.Id, null), CancellationToken.None)).Value;
        Assert.Equal("Szczegóły", Assert.Single(admin).Summary);
    }

    private Automation Manual(Guid author, string name, bool allowMembers, bool allowGuests)
    {
        var graph = new AutomationGraph(
            AutomationGraph.CurrentVersion,
            [
                new GraphNode("t", GraphNode.TriggerManual, null, new GraphPosition(0, 0), JsonSerializer.SerializeToElement(
                    new ManualTriggerConfig("Household"), FlowDefinition.Json)),
                new GraphNode("n", FlowAction.Notification, null, new GraphPosition(1, 0), JsonSerializer.SerializeToElement(
                    new FlowNotify([_world.Admin], "t", "b"), FlowDefinition.Json)),
            ],
            [new GraphEdge("e", "t", GraphEdge.Out, "n")]);
        var automation = Automation.Create(EventScope.Household, _world.Home, author, AutomationWorld.Now);
        automation.DefineGraph(name, AutomationKind.Automation, graph, allowMembers, allowGuests, author, false, true, AutomationWorld.Now);
        _world.Automations.Add(automation);
        return automation;
    }

    private Task<Result<Jarvis.Application.Automations.AutomationView>> Save(Guid user, string name, Guid[] notify, bool allowMembers, bool allowGuests)
    {
        var graph = new AutomationGraph(
            AutomationGraph.CurrentVersion,
            [
                new GraphNode("t", GraphNode.TriggerManual, null, new GraphPosition(0, 0), JsonSerializer.SerializeToElement(
                    new ManualTriggerConfig("Household"), FlowDefinition.Json)),
                new GraphNode("n", FlowAction.Notification, null, new GraphPosition(1, 0), JsonSerializer.SerializeToElement(
                    new FlowNotify(notify, "t", "b"), FlowDefinition.Json)),
            ],
            [new GraphEdge("e", "t", GraphEdge.Out, "n")]);
        return _world.Saver().Handle(
            new SaveAutomationCommand(user, null, "Household", _world.Home, name, graph, false, null, allowMembers, allowGuests),
            CancellationToken.None);
    }

    private Task<Result<FoundAutomation>> Find(Guid user, Guid? id = null, string? name = null) =>
        new FindManualHandler(_world.Automations, _world.Access)
            .Handle(new FindManualQuery(user, id, name, _world.Home, null), CancellationToken.None);

    private static string Code(IResultBase result) => Assert.IsType<AppError>(Assert.Single(result.Errors)).Code;
}

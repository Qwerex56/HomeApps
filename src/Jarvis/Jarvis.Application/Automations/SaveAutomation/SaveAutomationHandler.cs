using FluentResults;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.SaveAutomation;

internal sealed class SaveAutomationHandler(
    IAutomationRepository automations, AutomationAccess access, IAutomationTools tools, IHouseholdRoles roles, ISsrfGuard ssrf,
    IEventBus bus, AutomationSchedules schedules, TimeProvider time) : ICommandHandler<SaveAutomationCommand, AutomationView>
{
    public async Task<Result<AutomationView>> Handle(SaveAutomationCommand command, CancellationToken cancellationToken)
    {
        Automation automation;
        HouseholdRole? role = null;
        if (command.Id is { } id)
        {
            var found = await access.ManageAsync(id, command.UserId, cancellationToken);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            (automation, role) = found.Value;
        }
        else
        {
            if (!Enum.TryParse<EventScope>(command.Scope, true, out var scope) || !Enum.IsDefined(scope)
                || (scope == EventScope.Household) != (command.HouseholdId is not null))
            {
                return Result.Fail(AutomationErrors.Invalid);
            }

            if (command.HouseholdId is { } household)
            {
                var member = await access.MemberAsync(household, command.UserId, cancellationToken);
                if (member.IsFailed)
                {
                    return member.ToResult();
                }

                role = member.Value;
            }

            automation = Automation.Create(scope, command.HouseholdId, command.UserId, time.GetUtcNow());
        }

        if (command.ExpectedUpdatedAt is { } seen && command.Id is not null && automation.ChangedSince(seen))
        {
            return Result.Fail(AutomationErrors.ConcurrencyConflict);
        }

        // What it is stays: an automation does not turn into a scene, or the other way round.
        var kind = command.Id is null ? AutomationKind.Automation : automation.Kind;
        if (command.Kind is not null
            && (!Enum.TryParse(command.Kind, true, out AutomationKind asked) || !Enum.IsDefined(asked) || (command.Id is not null && asked != kind)))
        {
            return Result.Fail(AutomationErrors.Invalid);
        }

        kind = command.Id is null && command.Kind is not null ? Enum.Parse<AutomationKind>(command.Kind, true) : kind;
        var graph = command.Graph!;
        var problems = GraphValidator.Validate(graph, kind);
        if (problems.Count > 0)
        {
            return Result.Fail(problems.Select(p => AutomationErrors.InvalidNode(p.NodeId, p.Message)));
        }

        var actions = graph.Actions();
        if (!string.Equals(graph.TriggerScope, automation.Scope.ToString(), StringComparison.Ordinal))
        {
            return Result.Fail(AutomationErrors.Invalid);
        }

        var listed = actions.All.Any(a => a.Kind == FlowAction.McpTool || a.Jarvis?.Tools.Count > 0)
            ? (await tools.ListAsync(command.UserId, "automation:save", cancellationToken)).ToDictionary(t => t.Name, StringComparer.Ordinal)
            : [];
        var needsConfirmation = false;
        foreach (var action in actions.All)
        {
            if (action.Kind == FlowAction.McpTool)
            {
                if (!listed.TryGetValue(action.Tool!, out var tool))
                {
                    return Result.Fail(AutomationErrors.Invalid);
                }

                if (tool is { Kind: ToolSourceKind.Core, ReadOnly: false })
                {
                    return Result.Fail(AutomationErrors.ActionNeverAllowed);
                }

                if (!ToolScope.Fits(automation.HouseholdId, tool, action))
                {
                    return Result.Fail(AutomationErrors.Invalid);
                }

                needsConfirmation |= tool.Destructive;
            }
            else if (action.Kind == FlowAction.WebhookCall)
            {
                if (!Uri.TryCreate(action.Webhook!.Url, UriKind.Absolute, out var url) || !ssrf.Allows(url))
                {
                    return Result.Fail(EventErrors.InvalidWebhookUrl);
                }

                needsConfirmation = true;
            }
            else if (action.Kind == FlowAction.AskJarvis)
            {
                // 2.17: choosing a tool for Jarvis is the consent, so no confirmation is asked for.
                foreach (var name in action.Jarvis!.Tools)
                {
                    if (name == FlowJarvis.RunTool || (listed.TryGetValue(name, out var chosen) && chosen is { Kind: ToolSourceKind.Core, ReadOnly: false }))
                    {
                        return Result.Fail(AutomationErrors.ActionNeverAllowed);
                    }

                    if (chosen is null || !CatalogToolFilter.InScope(chosen, automation.HouseholdId))
                    {
                        return Result.Fail(AutomationErrors.Invalid);
                    }
                }
            }
            else if (automation.HouseholdId is { } household)
            {
                foreach (var recipient in action.Notify!.UserIds)
                {
                    if (await roles.GetRoleAsync(household, recipient, cancellationToken) is null)
                    {
                        return Result.Fail(AutomationErrors.Invalid);
                    }
                }
            }
        }

        var called = new Dictionary<Guid, string>();
        var authorOnlyCalls = false;
        var calls = graph.Calls();
        var children = calls.Count == 0
            ? []
            : (await automations.ListByIdAsync([.. calls.Select(c => c.Call.AutomationId).Distinct()], cancellationToken)).ToDictionary(a => a.Id);
        foreach (var (node, call) in calls)
        {
            var child = children.GetValueOrDefault(call.AutomationId);

            // 2.41 and 2.40: one of this person's list, in the same household or account, started by hand and never a scene.
            if (child is not { Kind: AutomationKind.Automation } || child.Graph.Manual is not { } manual || child.Scope != automation.Scope
                || child.HouseholdId != automation.HouseholdId || !AutomationPermissions.IsListed(child, command.UserId, role)
                || (child.AuthorOnlyRun && child.AuthorUserId != automation.AuthorUserId))
            {
                return Result.Fail(AutomationErrors.InvalidNode(node.Id, "This automation cannot be run by the scene."));
            }

            if (!SceneParameters.Fit(manual, call))
            {
                return Result.Fail(AutomationErrors.InvalidNode(node.Id, "The parameters do not fit the automation."));
            }

            called[child.Id] = child.Name;
            authorOnlyCalls |= child.AuthorOnlyRun;
        }

        bool IsAddonTool(string name) => listed.TryGetValue(name, out var t) && t.Kind == ToolSourceKind.HomeMix;

        // An admin's save runs as that admin, never as someone else; "self only" is judged for whom it runs as.
        var admin = role >= HouseholdRole.Admin;
        var effective = admin ? command.UserId : automation.AuthorUserId;
        // 2.40: a household's scene always needs an admin; an account's one calls only that account's automations.
        var selfOnly = kind == AutomationKind.Scene
            ? automation.Scope == EventScope.Account
            : FlowDefinition.IsSelfOnly(actions, effective, IsAddonTool, automation.Scope == EventScope.Household);
        if (automation.Scope == EventScope.Account && !selfOnly)
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        // 2.26, 2.27: "my account" is the account of whom the flow runs as: only in a flow the person writes for
        // themselves, never in one that waits for an admin or that someone else wrote.
        if (actions.All.Any(a => FlowDefinition.IsOwnAccountTool(a, IsAddonTool))
            && ((!selfOnly && !admin) || effective != automation.AuthorUserId))
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        if (needsConfirmation && !command.ConfirmActions && !automation.IsConfirmed(actions))
        {
            return Result.Fail(AutomationErrors.ConfirmationRequired);
        }

        var waited = command.Id is not null && automation.ApprovalStatus == ApprovalStatus.Pending;
        var now = time.GetUtcNow();
        var needsApproval = !selfOnly && !admin;
        var shared = automation.HouseholdId is not null;
        var authorOnly = shared
            && ((!admin && !needsApproval) || authorOnlyCalls || actions.All.Any(a => FlowDefinition.IsOwnAccountTool(a, IsAddonTool)));

        // Who else may run it is an admin's choice. Another's save keeps what an admin chose, or starts from the defaults.
        var (members, guests) = admin || !shared ? (command.AllowMembersToRun, command.AllowGuests)
            : command.Id is not null && !automation.AuthorOnlyRun ? (automation.AllowMembersToRun, automation.AllowGuests)
            : (true, false);
        automation.DefineGraph(
            command.Name, kind, graph, members, guests, effective, needsApproval, command.ConfirmActions, now, authorOnly);
        await schedules.RescheduleAsync(automation, cancellationToken);
        if (command.Id is null)
        {
            automations.Add(automation);
        }

        // 2.27: each save that waits is a new request; one that stops waiting closes the old one.
        if (automation.ApprovalStatus == ApprovalStatus.Pending)
        {
            await AutomationApprovals.RequestAsync(automation, roles, bus, cancellationToken, called);
        }
        else if (waited)
        {
            await AutomationApprovals.DecidedAsync(
                automation, admin, command.UserId, admin ? null : "Prośba wycofana: automatyzację zmieniono.", bus, now,
                cancellationToken);
        }

        return AutomationView.Of(automation, command.UserId, role);
    }
}

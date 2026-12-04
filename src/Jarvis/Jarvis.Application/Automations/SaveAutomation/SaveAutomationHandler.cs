using FluentResults;
using HomeApps.BuildingBlocks.Application.Messaging;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;

namespace Jarvis.Application.Automations.SaveAutomation;

internal sealed class SaveAutomationHandler(
    IAutomationRepository automations, AutomationAccess access, IAutomationTools tools, IHouseholdRoles roles, ISsrfGuard ssrf,
    TimeProvider time) : ICommandHandler<SaveAutomationCommand, AutomationView>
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

        var trigger = command.Trigger;
        var actions = new FlowActions(command.Actions ?? [], command.ElseActions ?? []);
        if (!FlowDefinition.IsValid(trigger, command.Condition, actions)
            || !string.Equals(trigger!.Scope, automation.Scope.ToString(), StringComparison.Ordinal))
        {
            return Result.Fail(AutomationErrors.Invalid);
        }

        var listed = actions.All.Any(a => a.Kind == FlowAction.McpTool)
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

        bool IsAddonTool(string name) => listed.TryGetValue(name, out var t) && t.Kind == ToolSourceKind.HomeMix;
        var selfOnly = FlowDefinition.IsSelfOnly(actions, automation.AuthorUserId, IsAddonTool);
        if (automation.Scope == EventScope.Account && !selfOnly)
        {
            return Result.Fail(EventErrors.Forbidden);
        }

        if (needsConfirmation && !command.ConfirmActions && !automation.IsConfirmed(actions))
        {
            return Result.Fail(AutomationErrors.ConfirmationRequired);
        }

        // A flow that concerns only its author keeps running as the author, whoever edits it.
        var admin = role >= HouseholdRole.Admin;
        var effective = selfOnly || !admin ? automation.AuthorUserId : command.UserId;
        automation.Define(
            command.Name, trigger, command.Condition, actions, effective, needsApproval: !selfOnly && !admin,
            command.ConfirmActions, time.GetUtcNow());
        if (command.Id is null)
        {
            automations.Add(automation);
        }

        return AutomationView.Of(automation);
    }
}

using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.SaveAutomation;

/// <summary>
/// household-events 2.19, 2.24, 2.26, 2.27: creates (<paramref name="Id"/> is <c>null</c>) or changes an automation. A
/// household automation of a Member that does more than concern them waits for an admin.
/// </summary>
public sealed record SaveAutomationCommand(
    Guid UserId, Guid? Id, string? Scope, Guid? HouseholdId, string Name, FlowTrigger? Trigger, FlowCondition? Condition,
    IReadOnlyList<FlowAction>? Actions, IReadOnlyList<FlowAction>? ElseActions, bool ConfirmActions) : ICommand<AutomationView>;

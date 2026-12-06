using Jarvis.Domain.Automations;

namespace Jarvis.Api.Requests;

public sealed record SaveAutomationRequest(
    string? Scope, Guid? HouseholdId, string Name, FlowTrigger? Trigger, FlowCondition? Condition,
    IReadOnlyList<FlowAction>? Actions, IReadOnlyList<FlowAction>? ElseActions, bool ConfirmActions = false);

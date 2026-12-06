using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.EvaluateEvent;

/// <summary>
/// household-events 2.20–2.29: one automation meets one event. Rights are checked now, the actions go through the same
/// gate as JARVIS's, and the outcome is kept as a run.
/// </summary>
public sealed record RunAutomationCommand(Guid AutomationId, AutomationSignal Signal) : ICommand;

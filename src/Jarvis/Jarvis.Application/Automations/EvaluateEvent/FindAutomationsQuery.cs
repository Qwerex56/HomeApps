using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.EvaluateEvent;

/// <summary>The switched-on automations that may care about the event.</summary>
public sealed record FindAutomationsQuery(AutomationSignal Signal) : IQuery<IReadOnlyList<Guid>>;

using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.RunScheduled;

/// <summary>automations 2.10, 2.11: the time of a scheduled automation has come.</summary>
public sealed record RunScheduledCommand(Guid AutomationId) : ICommand;

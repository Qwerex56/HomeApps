using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.RescheduleAutomations;

/// <summary>automations §4: the household moved to another time zone, so its schedules are counted anew.</summary>
public sealed record RescheduleHouseholdCommand(Guid HouseholdId, string TimeZone) : ICommand;

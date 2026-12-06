using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.RememberTimeZone;

/// <summary>household-events 2.21: the time zone of a person's account, for the hours of their account automations.</summary>
public sealed record RememberTimeZoneCommand(Guid UserId, string? TimeZone) : ICommand;

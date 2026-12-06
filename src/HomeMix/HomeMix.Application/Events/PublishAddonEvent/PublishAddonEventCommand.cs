using System.Text.Json;
using HomeApps.BuildingBlocks.Application.Messaging;

namespace HomeMix.Application.Events.PublishAddonEvent;

/// <summary>household-events 2.8: an add-on's page or tool announces an event on the person's behalf.</summary>
public sealed record PublishAddonEventCommand(Guid InstallationId, string Type, string Summary, JsonElement? Data) : ICommand;

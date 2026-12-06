using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.DeleteAutomation;

public sealed record DeleteAutomationCommand(Guid UserId, Guid Id) : ICommand;

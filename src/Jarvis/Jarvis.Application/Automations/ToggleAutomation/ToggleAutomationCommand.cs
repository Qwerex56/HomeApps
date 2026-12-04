using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.ToggleAutomation;

public sealed record ToggleAutomationCommand(Guid UserId, Guid Id, bool Enabled) : ICommand<AutomationView>;

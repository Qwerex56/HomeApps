using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.DisableAutomations;

/// <summary>
/// household-events §4: what an automation needs is gone. Exactly one of the targets is meant: an archived household, a
/// disabled person, a removed device of a household, or a removed add-on of a household or an account.
/// </summary>
public sealed record DisableAutomationsCommand(
    string Reason, Guid? HouseholdId = null, Guid? UserId = null, Guid? DeviceId = null, string? AddonId = null) : ICommand;

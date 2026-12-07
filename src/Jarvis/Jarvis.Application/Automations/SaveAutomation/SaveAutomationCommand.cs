using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.SaveAutomation;

/// <summary>
/// household-events 2.19, 2.24, 2.26, 2.27: creates (<paramref name="Id"/> is <c>null</c>) or changes an automation. A
/// household automation of a Member that does more than concern them waits for an admin. <paramref name="ExpectedUpdatedAt"/>
/// is the save the editor was loaded from: a later one is not overwritten (automations 2.33).
/// </summary>
public sealed record SaveAutomationCommand(
    Guid UserId, Guid? Id, string? Scope, Guid? HouseholdId, string Name, AutomationGraph? Graph, bool ConfirmActions,
    string? Kind = null, bool AllowMembersToRun = true, bool AllowGuests = false, DateTimeOffset? ExpectedUpdatedAt = null)
    : ICommand<AutomationView>;

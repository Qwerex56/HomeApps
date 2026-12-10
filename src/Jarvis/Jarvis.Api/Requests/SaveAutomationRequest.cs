using Jarvis.Domain.Automations;

namespace Jarvis.Api.Requests;

public sealed record SaveAutomationRequest(
    string? Scope, Guid? HouseholdId, string Name, AutomationGraph? Graph, string? Kind = null, bool AllowMembersToRun = true,
    bool AllowGuests = false, bool ConfirmActions = false, DateTimeOffset? ExpectedUpdatedAt = null);

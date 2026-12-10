using System.Text.Json;
using Jarvis.Domain.Automations;

namespace Jarvis.Api.Requests;

public sealed record DryRunAutomationRequest(
    string? Scope, AutomationGraph? Graph, Guid? AutomationId = null, Guid? HouseholdId = null, string? Kind = null,
    Guid? SampleEventId = null, Dictionary<string, JsonElement>? Inputs = null);

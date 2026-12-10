using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.39: the settings of an <c>automation_call</c> node of a scene.</summary>
/// <param name="Inputs">The parameters of the called automation's manual trigger; values may be expressions.</param>
public sealed record AutomationCallConfig(Guid AutomationId, JsonElement? Inputs = null);

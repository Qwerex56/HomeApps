using System.Text.Json;
using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.RunManual;

/// <summary>automations 2.5–2.8: a person runs a manual automation. <paramref name="Via"/> is <c>app</c> or <c>jarvis</c>.</summary>
public sealed record RunManualCommand(Guid UserId, Guid AutomationId, IReadOnlyDictionary<string, JsonElement>? Inputs, string Via = "app", bool Satellite = false)
    : ICommand<AutomationRunResultView>;

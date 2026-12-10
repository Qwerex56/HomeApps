using System.Text.Json;
using HomeApps.BuildingBlocks.Application.Messaging;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.DryRun;

/// <summary>
/// automations 2.35, 2.31: tries a saved or unsaved graph with the rights of the person editing it. Reading tools,
/// filters and conditions run; whatever changes something is left out. Nothing of the flow or a run is kept.
/// <paramref name="Inputs"/> are the parameters of a manual flow, or the sample data of an event when no
/// <paramref name="SampleEventId"/> names a real one.
/// </summary>
public sealed record DryRunCommand(
    Guid UserId, Guid? AutomationId, Guid? HouseholdId, string? Scope, string? Kind, AutomationGraph? Graph,
    Guid? SampleEventId, IReadOnlyDictionary<string, JsonElement>? Inputs) : ICommand<AutomationRunResultView>;

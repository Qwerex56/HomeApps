using System.Text.Json;
using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.SampleTool;

/// <summary>
/// automations 2.27, 2.31: runs a read-only tool now with the editor's own rights and remembers the shape of its answer,
/// never the answer.
/// </summary>
public sealed record SampleToolCommand(Guid UserId, Guid? HouseholdId, string Tool, JsonElement? Args) : ICommand<SampleSchemaView>;

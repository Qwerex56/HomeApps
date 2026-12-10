using System.Text.Json;
using HomeApps.BuildingBlocks.Application.Messaging;

namespace Jarvis.Application.Automations.RunChild;

/// <summary>automations 2.40: a scene's block starts an automation, which acts with its own rights and approvals.</summary>
public sealed record RunChildCommand(
    Guid AutomationId, Guid SceneId, Guid ParentRunId, IReadOnlyDictionary<string, JsonElement> Inputs, Guid? By, int Depth,
    bool Satellite, TimeSpan Left) : ICommand<ChildRunResult>;

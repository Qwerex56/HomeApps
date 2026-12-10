using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>automations 2.39: a manual automation a scene may run, with what it asks for and what it gives back.</summary>
public sealed record CallableAutomation(Guid Id, string Name, IReadOnlyList<ManualInputParam> Inputs, IReadOnlyList<string> Outputs);

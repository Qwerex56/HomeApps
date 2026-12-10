namespace Jarvis.Application.Abstractions;

/// <param name="Chain">The models that may answer, in order.</param>
/// <param name="Tools">The only tools the model is told about.</param>
/// <param name="Call">Carries out a call the model asks for (name, JSON arguments) and gives back what to tell it.</param>
public sealed record AutomationBrainRequest(
    IReadOnlyList<ResolvedModelTarget> Chain, string SystemPrompt, string Prompt, IReadOnlyList<AutomationTool> Tools,
    Func<string, string, CancellationToken, Task<string>> Call);

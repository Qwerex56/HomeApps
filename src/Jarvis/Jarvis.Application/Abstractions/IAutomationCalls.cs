using Jarvis.Application.Automations.RunChild;

namespace Jarvis.Application.Abstractions;

/// <summary>
/// automations 2.40: runs an automation a scene calls, in a scope of its own and behind the same turn-taking as its other
/// runs. The caller has already made sure it is not a scene (2.41), so no turn waits for itself.
/// </summary>
public interface IAutomationCalls
{
    Task<ChildRunResult> RunChildAsync(RunChildCommand command, CancellationToken cancellationToken);
}

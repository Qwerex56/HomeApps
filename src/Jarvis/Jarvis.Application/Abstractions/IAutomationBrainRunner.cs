namespace Jarvis.Application.Abstractions;

/// <summary>automations 2.16, 2.17: the model's tool loop for a block of an automation: no conversation, no confirmation.</summary>
public interface IAutomationBrainRunner
{
    /// <summary>The answer; <see cref="BrainFinished.ModelSource"/> is <c>null</c> when no model answered.</summary>
    Task<BrainFinished> RunAsync(AutomationBrainRequest request, CancellationToken cancellationToken);
}

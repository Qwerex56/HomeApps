namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.29: brakes against loops, also through services that say nothing about who caused a change.</summary>
public interface IAutomationThrottle
{
    /// <summary>Counts a run; <c>false</c> when the automation ran too often in the last minute.</summary>
    bool TryRun(Guid automationId);

    /// <summary>Takes the target; <c>false</c> when this automation changed it a moment ago.</summary>
    bool TryChange(Guid automationId, string target);
}

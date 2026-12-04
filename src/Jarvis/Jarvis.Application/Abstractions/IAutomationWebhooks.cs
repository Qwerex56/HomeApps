namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.19: an automation's POST to a public https address.</summary>
public interface IAutomationWebhooks
{
    /// <summary><c>null</c> when the receiver accepted it, else what went wrong.</summary>
    Task<string?> PostAsync(Uri url, string body, CancellationToken cancellationToken);
}

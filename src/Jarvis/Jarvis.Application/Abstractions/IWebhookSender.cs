namespace Jarvis.Application.Abstractions;

/// <summary>household-events 2.15: one signed POST to a receiver.</summary>
public interface IWebhookSender
{
    /// <summary><c>null</c> when the receiver accepted it, else what went wrong.</summary>
    Task<string?> SendAsync(Uri url, string secret, Guid eventId, string body, CancellationToken cancellationToken);
}

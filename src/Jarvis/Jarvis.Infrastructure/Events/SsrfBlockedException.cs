namespace Jarvis.Infrastructure.Events;

/// <summary>The connect callback refused the address (not public, or this instance itself); the API maps it to <c>jarvis.llm_ssrf_blocked</c>.</summary>
public sealed class SsrfBlockedException(string message) : HttpRequestException(message)
{
    /// <summary>The handler wraps what the connect callback throws; this finds the guard's exception either way.</summary>
    public static bool IsBlocked(Exception exception) => exception is SsrfBlockedException || exception.InnerException is SsrfBlockedException;
}

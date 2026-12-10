namespace Jarvis.Domain.Automations;

/// <summary>An expression that cannot be read or has no value; the message names the field, never its content.</summary>
public sealed class ExpressionException : Exception
{
    public ExpressionException() { }

    public ExpressionException(string message)
        : base(message) { }

    public ExpressionException(string message, Exception innerException)
        : base(message, innerException) { }
}

namespace Jarvis.Domain.Automations;

/// <param name="FromPort"><c>out</c>, or <c>true</c> / <c>false</c> for the two ways out of a condition.</param>
public sealed record GraphEdge(string Id, string From, string FromPort, string To)
{
    public const string Out = "out";
    public const string True = "true";
    public const string False = "false";
}

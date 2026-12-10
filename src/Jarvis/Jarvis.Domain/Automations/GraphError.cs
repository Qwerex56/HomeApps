namespace Jarvis.Domain.Automations;

/// <summary>One thing wrong with a graph; <paramref name="NodeId"/> says which block, when one is to blame.</summary>
public sealed record GraphError(string? NodeId, string Message);

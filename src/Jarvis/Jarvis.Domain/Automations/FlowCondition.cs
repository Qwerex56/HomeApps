namespace Jarvis.Domain.Automations;

/// <param name="Op"><c>and</c> or <c>or</c>.</param>
public sealed record FlowCondition(string Op, IReadOnlyList<FlowRule> Rules);

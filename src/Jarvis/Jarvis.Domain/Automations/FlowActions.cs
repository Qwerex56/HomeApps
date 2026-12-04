namespace Jarvis.Domain.Automations;

/// <summary>What runs when the condition holds, and otherwise.</summary>
public sealed record FlowActions(IReadOnlyList<FlowAction> Then, IReadOnlyList<FlowAction> Else)
{
    public IEnumerable<FlowAction> All => Then.Concat(Else);
}

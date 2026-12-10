namespace Jarvis.Domain.Automations;

/// <summary>automations 2.14: the settings of a <c>filter</c> node; the rules name fields of one element (<c>.</c> is the element).</summary>
/// <param name="List">One expression that gives the list.</param>
/// <param name="Op"><c>and</c> or <c>or</c>.</param>
public sealed record FilterConfig(string List, string Op, IReadOnlyList<FlowRule> Rules)
{
    public const int MaxInput = 500;
    public const int MaxOutput = 100;
}

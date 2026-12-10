using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>The expressions written anywhere in a node's settings (2.21).</summary>
public static class NodeExpressions
{
    /// <exception cref="ExpressionException">One of the texts does not parse.</exception>
    public static IEnumerable<Expression> Of(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return GraphNode.IsTrigger(node.Type) || node.Config is not { } config
            ? []
            : Strings(config).Where(ExpressionParser.HasExpression)
                .SelectMany(ExpressionParser.Parse).Select(p => p.Expression).OfType<Expression>();
    }

    /// <summary>
    /// As <see cref="Of"/>, for graphs saved before expressions were checked: a text that does not parse is left out
    /// here and fails its own block when it runs.
    /// </summary>
    public static IEnumerable<Expression> TryOf(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return GraphNode.IsTrigger(node.Type) || node.Config is not { } config
            ? []
            : Strings(config).Where(ExpressionParser.HasExpression).SelectMany(Readable);
    }

    private static IEnumerable<Expression> Readable(string text)
    {
        try
        {
            return [.. ExpressionParser.Parse(text).Select(p => p.Expression).OfType<Expression>()];
        }
        catch (ExpressionException)
        {
            return [];
        }
    }

    private static IEnumerable<string> Strings(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => [value.GetString()!],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Strings),
        JsonValueKind.Object => value.EnumerateObject().SelectMany(p => Strings(p.Value)),
        _ => [],
    };
}

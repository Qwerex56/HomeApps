using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.22, A4: a path and a chain of functions of a white list; no operators, loops or code.</summary>
public static class ExpressionParser
{
    private const string Open = "{{";
    private const string Close = "}}";

    public static bool HasExpression(string? text) => text?.Contains(Open, StringComparison.Ordinal) == true;

    /// <exception cref="ExpressionException">The text is not well formed or names an unknown function or argument.</exception>
    public static IReadOnlyList<TemplatePart> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = new List<TemplatePart>();
        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf(Open, at, StringComparison.Ordinal);
            if (open < 0)
            {
                parts.Add(new TemplatePart(text[at..]));
                break;
            }

            if (open > at)
            {
                parts.Add(new TemplatePart(text[at..open]));
            }

            var segments = Split(text, open + Open.Length, out at);
            parts.Add(new TemplatePart(null, Read(segments)));
        }

        return parts;
    }

    /// <summary>Cuts an expression at the pipes outside quotes; <paramref name="after"/> is what follows its <c>}}</c>.</summary>
    private static List<string> Split(string text, int from, out int after)
    {
        var segments = new List<string>();
        var current = new StringBuilder();
        char? quote = null;
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (quote is null && string.CompareOrdinal(text, i, Close, 0, Close.Length) == 0)
            {
                segments.Add(current.ToString().Trim());
                after = i + Close.Length;
                return segments;
            }

            if (quote is null && c == '|')
            {
                segments.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            if (c is '"' or '\'')
            {
                quote = quote is null ? c : quote == c ? null : quote;
            }

            current.Append(c);
        }

        throw new ExpressionException("Wstawka nie jest zamknięta znakami }}.");
    }

    private static Expression Read(List<string> segments) =>
        new(Path(segments[0]), segments[0], [.. segments.Skip(1).Select(Function)]);

    private static List<object> Path(string path)
    {
        var steps = new List<object>();
        foreach (var part in path.Split('.'))
        {
            var bracket = part.IndexOf('[', StringComparison.Ordinal);
            var name = bracket < 0 ? part : part[..bracket];
            if (name.Length == 0 || name.Any(c => !char.IsLetterOrDigit(c) && c is not ('_' or '-')))
            {
                throw new ExpressionException($"Niepoprawna ścieżka „{path}”.");
            }

            steps.Add(name);
            var rest = bracket < 0 ? string.Empty : part[bracket..];
            while (rest.Length > 0)
            {
                var end = rest.IndexOf(']', StringComparison.Ordinal);
                if (rest[0] != '[' || end < 0 || !int.TryParse(rest[1..end], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var index))
                {
                    throw new ExpressionException($"Niepoprawna ścieżka „{path}”.");
                }

                steps.Add(index);
                rest = rest[(end + 1)..];
            }
        }

        return steps;
    }

    private static ExpressionFunction Function(string text)
    {
        var space = text.IndexOf(' ', StringComparison.Ordinal);
        var name = space < 0 ? text : text[..space];
        var argument = space < 0 ? null : text[(space + 1)..].Trim();
        JsonElement? value = argument is null ? null : Literal(argument);
        var number = value is { ValueKind: JsonValueKind.Number };
        var whole = number && value!.Value.TryGetInt32(out var n) && n >= 0;
        var word = value is { ValueKind: JsonValueKind.String };
        var valid = name switch
        {
            "upper" or "lower" or "trim" or "abs" or "count" or "first" or "last" or "sum" or "min" or "max" or "avg" or "ago" => value is null,
            "truncate" => whole,
            "default" => value is not null,
            "round" => value is null || (whole && value.Value.GetInt32() <= 10),
            "add" or "sub" or "mul" => number,
            "div" => number && value!.Value.GetDouble() != 0,
            "plusMinutes" => number && Math.Abs(value!.Value.GetDouble()) <= 5_256_000,
            "join" or "pluck" => word,
            "sort" => value is null || word,
            "date" => word && IsFormat(value!.Value.GetString()!),
            _ => throw new ExpressionException($"Nieznana funkcja „{name}”."),
        };
        return valid
            ? new ExpressionFunction(name, value is { } v ? [v] : [])
            : throw new ExpressionException($"Zły argument funkcji „{name}”.");
    }

    private static JsonElement Literal(string text)
    {
        if (text.Length >= 2 && text[0] is '"' or '\'' && text[^1] == text[0])
        {
            return JsonSerializer.SerializeToElement(text[1..^1]);
        }

        if (text.Contains(' ', StringComparison.Ordinal) || text.Contains('"', StringComparison.Ordinal))
        {
            throw new ExpressionException($"Funkcja przyjmuje jeden argument; tekst ze spacjami zapisz w cudzysłowie ({text}).");
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number))
        {
            return JsonSerializer.SerializeToElement(number);
        }

        return text is "true" or "false" ? JsonSerializer.SerializeToElement(text == "true") : JsonSerializer.SerializeToElement(text);
    }

    private static bool IsFormat(string format)
    {
        try
        {
            _ = DateTimeOffset.UnixEpoch.ToString(format, CultureInfo.InvariantCulture);
            return format.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

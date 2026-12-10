using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Domain.Automations;

/// <summary>
/// automations 2.22–2.24: one expression alone keeps the type of its value; inside a longer text it gives text. A value that
/// is not there (and has no <c>default</c>) is an error, never an empty string.
/// </summary>
public static class ExpressionEvaluator
{
    /// <exception cref="ExpressionException">A path has no value, or a function meets a value it cannot work on.</exception>
    public static JsonElement Evaluate(string template, ExpressionScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var parts = ExpressionParser.Parse(template);
        if (parts is [{ Expression: { } only }])
        {
            return Value(only, scope);
        }

        var text = new StringBuilder();
        foreach (var part in parts)
        {
            text.Append(part.Expression is { } expression ? Text(Value(expression, scope)) : part.Text);
        }

        return Element(text.ToString());
    }

    /// <summary>
    /// The side of a condition: one expression alone that has no value gives <c>null</c>, so the comparison decides (2.13).
    /// A longer text still needs all of its values.
    /// </summary>
    /// <exception cref="ExpressionException">As <see cref="Evaluate"/>, except for a lone expression without a value.</exception>
    public static JsonElement? EvaluateOrNull(string template, ExpressionScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return ExpressionParser.Parse(template) is [{ Expression: { } only }] ? Find(only, scope) : Evaluate(template, scope);
    }

    /// <summary>A value as it reads inside a text.</summary>
    public static string Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(Text)),
        _ => value.GetRawText(),
    };

    private static JsonElement Value(Expression expression, ExpressionScope scope) =>
        Find(expression, scope) ?? throw new ExpressionException($"Brak wartości „{expression.Text}”.");

    private static JsonElement? Find(Expression expression, ExpressionScope scope)
    {
        var value = Resolve(scope.Data, expression.Path);
        foreach (var function in expression.Functions)
        {
            // A missing value passes through the chain until a default takes its place.
            if (function.Name == "default")
            {
                value = value is null || value is { ValueKind: JsonValueKind.String } v && v.GetString()!.Length == 0 ? function.Arguments[0] : value;
            }
            else if (value is { } present)
            {
                value = Apply(function, present, scope);
            }
        }

        return value;
    }

    /// <summary>A dot is first part of a name (devices namespace their values) and only then a path.</summary>
    private static JsonElement? Resolve(JsonNode? node, IReadOnlyList<object> path)
    {
        var at = 0;
        while (at < path.Count)
        {
            if (path[at] is int index)
            {
                if (node is not JsonArray list || (index < 0 ? index + list.Count : index) is var i && (i < 0 || i >= list.Count))
                {
                    return null;
                }

                node = list[index < 0 ? index + list.Count : index];
                at++;
                continue;
            }

            if (node is not JsonObject members)
            {
                return null;
            }

            var end = at;
            while (end < path.Count && path[end] is string)
            {
                end++;
            }

            JsonNode? next = null;
            for (; end > at; end--)
            {
                if (members.TryGetPropertyValue(string.Join('.', path.Skip(at).Take(end - at)), out next))
                {
                    break;
                }
            }

            if (end == at)
            {
                return null;
            }

            node = next;
            at = end;
        }

        return node is null ? null : Element(node) is { ValueKind: not JsonValueKind.Null } found ? found : null;
    }

    private static JsonElement? Apply(ExpressionFunction function, JsonElement value, ExpressionScope scope)
    {
        var name = function.Name;
        var argument = function.Arguments.Count > 0 ? function.Arguments[0] : default;
        switch (name)
        {
            case "upper":
                return Element(Text(value).ToUpper(CultureInfo.InvariantCulture));
            case "lower":
                return Element(Text(value).ToLower(CultureInfo.InvariantCulture));
            case "trim":
                return Element(Text(value).Trim());
            case "truncate":
                var text = Text(value);
                var length = argument.GetInt32();
                return Element(text.Length <= length ? text : text[..length]);
            case "round":
                return Number(Math.Round(AsNumber(value, name), argument.ValueKind == JsonValueKind.Number ? argument.GetInt32() : 0, MidpointRounding.AwayFromZero), name);
            case "abs":
                return Number(Math.Abs(AsNumber(value, name)), name);
            case "add":
                return Number(AsNumber(value, name) + argument.GetDouble(), name);
            case "sub":
                return Number(AsNumber(value, name) - argument.GetDouble(), name);
            case "mul":
                return Number(AsNumber(value, name) * argument.GetDouble(), name);
            case "div":
                return Number(AsNumber(value, name) / argument.GetDouble(), name);
            case "date":
                return Element(TimeZoneInfo.ConvertTime(AsTime(value, name), scope.Zone).ToString(argument.GetString(), CultureInfo.InvariantCulture));
            case "ago":
                return Element(Ago(scope.Now - AsTime(value, name)));
            case "plusMinutes":
                var from = AsTime(value, name);
                try
                {
                    return Element(from.AddMinutes(argument.GetDouble()).ToString("O", CultureInfo.InvariantCulture));
                }
                catch (ArgumentOutOfRangeException)
                {
                    throw new ExpressionException($"Funkcja „{name}” dała datę spoza zakresu.");
                }
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new ExpressionException($"Funkcja „{name}” działa na liście.");
        }

        var items = value.EnumerateArray().ToList();
        return name switch
        {
            "count" => Element(items.Count),
            "first" => items.Count == 0 ? null : items[0],
            "last" => items.Count == 0 ? null : items[^1],
            "join" => Element(string.Join(argument.GetString(), items.Select(Text))),
            "pluck" => Element(items.Select(i => Field(i, Text(argument))).OfType<JsonElement>().ToList()),
            "sort" => Element(Sorted(items, argument.ValueKind == JsonValueKind.String ? argument.GetString() : null)),
            "sum" => Number(items.Sum(i => AsNumber(i, name)), name),
            "min" => items.Count == 0 ? null : Number(items.Min(i => AsNumber(i, name)), name),
            "max" => items.Count == 0 ? null : Number(items.Max(i => AsNumber(i, name)), name),
            "avg" => items.Count == 0 ? null : Number(items.Average(i => AsNumber(i, name)), name),
            _ => throw new ExpressionException($"Nieznana funkcja „{name}”."),
        };
    }

    private static JsonElement? Field(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) ? value : null;

    /// <summary>Numbers by value, everything else by its text; items without the field go last.</summary>
    private static List<JsonElement> Sorted(List<JsonElement> items, string? field) =>
    [
        .. items
            .Select(item => (item, key: field is null ? item : Field(item, field)))
            .OrderBy(x => x.key is null)
            .ThenBy(x => x.key is { ValueKind: JsonValueKind.Number } n ? n.GetDouble() : 0)
            .ThenBy(x => x.key is { } k ? Text(k) : string.Empty, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.item),
    ];

    private static double AsNumber(JsonElement value, string function) => value.ValueKind switch
    {
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) => n,
        _ => throw new ExpressionException($"Funkcja „{function}” potrzebuje liczby."),
    };

    private static DateTimeOffset AsTime(JsonElement value, string function) =>
        value.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? at
            : throw new ExpressionException($"Funkcja „{function}” potrzebuje daty.");

    private static string Ago(TimeSpan since) =>
        since.TotalMinutes < 1 ? "przed chwilą"
        : since.TotalHours < 1 ? $"{(int)since.TotalMinutes} min temu"
        : since.TotalDays < 1 ? $"{(int)since.TotalHours} godz. temu"
        : since.TotalDays < 2 ? "1 dzień temu"
        : $"{(int)since.TotalDays} dni temu";

    private static JsonElement Number(double number, string function) =>
        !double.IsFinite(number) ? throw new ExpressionException($"Funkcja „{function}” dała wynik, który nie jest liczbą.")
        : number == Math.Truncate(number) && Math.Abs(number) < 1e15 ? Element((long)number)
        : Element(number);

    private static JsonElement Element<T>(T value) => JsonSerializer.SerializeToElement(value);
}

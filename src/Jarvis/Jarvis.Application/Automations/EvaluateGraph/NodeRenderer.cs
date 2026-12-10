using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations.EvaluateGraph;

/// <summary>automations 2.23–2.25: fills the expressions of a node in; a field over its limit is an error, never cut.</summary>
internal static class NodeRenderer
{
    public static FlowAction Action(FlowAction action, ExpressionScope scope) => action.Kind switch
    {
        FlowAction.Notification => action with
        {
            Notify = action.Notify! with
            {
                Title = Field(action.Notify.Title, "tytuł powiadomienia", FlowDefinition.MaxNotifyTitleLength, scope, required: true),
                Body = Field(action.Notify.Body, "treść powiadomienia", FlowDefinition.MaxNotifyBodyLength, scope),
            },
        },
        FlowAction.AskJarvis => action with
        {
            Jarvis = action.Jarvis! with { Prompt = Field(action.Jarvis.Prompt, "polecenie dla Jarvisa", FlowJarvis.MaxPromptLength, scope, required: true) },
        },
        FlowAction.WebhookCall => action.Webhook!.Body is { } body
            ? action with { Webhook = action.Webhook with { Body = Field(body, "treść webhooka", FlowDefinition.MaxArgumentLength, scope) } }
            : action,
        _ => action.Args is { ValueKind: JsonValueKind.Object } args
            ? action with { Args = Arguments(args, scope) }
            : action,
    };

    /// <summary>A value of a rule or an output: with expressions filled in, otherwise as written.</summary>
    public static JsonElement Value(JsonElement value, ExpressionScope scope) =>
        value.ValueKind == JsonValueKind.String && ExpressionParser.HasExpression(value.GetString())
            ? ExpressionEvaluator.Evaluate(value.GetString()!, scope)
            : value;

    private static string Field(string text, string name, int limit, ExpressionScope scope, bool required = false)
    {
        if (!ExpressionParser.HasExpression(text))
        {
            return text;
        }

        var filled = ExpressionEvaluator.Text(ExpressionEvaluator.Evaluate(text, scope));
        if (required && string.IsNullOrWhiteSpace(filled))
        {
            throw new ExpressionException($"Pusta wartość: {name}.");
        }

        return filled.Length <= limit ? filled : throw TooLong(name, limit);
    }

    private static JsonElement Arguments(JsonElement args, ExpressionScope scope)
    {
        var filled = new JsonObject();
        foreach (var property in args.EnumerateObject())
        {
            filled[property.Name] = Argument(property.Name, property.Value, scope);
        }

        return JsonSerializer.SerializeToElement(filled);
    }

    private static JsonNode? Argument(string name, JsonElement value, ExpressionScope scope)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                return new JsonObject(value.EnumerateObject().Select(p => KeyValuePair.Create(p.Name, Argument(name, p.Value, scope))));
            case JsonValueKind.Array:
                return new JsonArray([.. value.EnumerateArray().Select(item => Argument(name, item, scope))]);
            case JsonValueKind.String when ExpressionParser.HasExpression(value.GetString()):
                var result = ExpressionEvaluator.Evaluate(value.GetString()!, scope);
                var length = result.ValueKind == JsonValueKind.String ? result.GetString()!.Length : result.GetRawText().Length;
                return length <= FlowDefinition.MaxArgumentLength
                    ? JsonSerializer.SerializeToNode(result)
                    : throw TooLong($"argument {name}", FlowDefinition.MaxArgumentLength);
            default:
                return JsonSerializer.SerializeToNode(value);
        }
    }

    private static ExpressionException TooLong(string name, int limit) => new($"Za długa wartość: {name} (limit {limit} znaków).");
}

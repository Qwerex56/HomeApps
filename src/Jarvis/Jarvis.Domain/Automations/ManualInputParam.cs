using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.6: one question a manual run asks. Without a <paramref name="Default"/> it must be answered.</summary>
/// <param name="Type"><c>text</c>, <c>number</c>, <c>boolean</c> or <c>choice</c>.</param>
public sealed record ManualInputParam(
    string Name, string Type, string? Label = null, JsonElement? Default = null, IReadOnlyList<string>? Options = null)
{
    public const string Text = "text";
    public const string Number = "number";
    public const string Boolean = "boolean";
    public const string Choice = "choice";

    public const int MaxNameLength = 40;
    public const int MaxTextLength = 2000;
    public const int MaxOptions = 20;

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(Name) && Name.Length <= MaxNameLength && Label is not { Length: > MaxNameLength * 2 }
        && Type is Text or Number or Boolean or Choice
        && (Type != Choice || (Options is { Count: > 0 and <= MaxOptions } && Options.All(o => !string.IsNullOrWhiteSpace(o))))
        && (Default is not { ValueKind: not JsonValueKind.Null } value || Accepts(value));

    public bool Accepts(JsonElement value) => Type switch
    {
        Text => value.ValueKind == JsonValueKind.String && value.GetString()!.Length <= MaxTextLength,
        Number => value.ValueKind == JsonValueKind.Number,
        Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        Choice => value.ValueKind == JsonValueKind.String && Options?.Contains(value.GetString()!) == true,
        _ => false,
    };
}

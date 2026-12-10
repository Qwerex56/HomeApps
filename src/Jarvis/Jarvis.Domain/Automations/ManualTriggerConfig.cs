using System.Text.Json;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.5, 2.6: the settings of a <c>trigger_manual</c> node.</summary>
public sealed record ManualTriggerConfig(string Scope, IReadOnlyList<ManualInputParam>? Inputs = null)
{
    public const int MaxInputs = 5;

    public bool IsValid() =>
        Inputs is null
        || (Inputs.Count <= MaxInputs && Inputs.All(i => i is not null && i.IsValid())
            && Inputs.Select(i => i.Name).Distinct(StringComparer.Ordinal).Count() == Inputs.Count);

    /// <summary>
    /// The values of one run: what was given, else the default. <c>null</c> for an unknown name, a value of the wrong kind
    /// or a required parameter left out.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? Resolve(IReadOnlyDictionary<string, JsonElement>? given)
    {
        var declared = Inputs ?? [];
        if (given is not null && given.Keys.Any(k => declared.All(i => i.Name != k)))
        {
            return null;
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var input in declared)
        {
            if (given is not null && given.TryGetValue(input.Name, out var value) && value.ValueKind != JsonValueKind.Null)
            {
                if (!input.Accepts(value))
                {
                    return null;
                }

                values[input.Name] = value;
            }
            else if (input.Default is { ValueKind: not JsonValueKind.Null } fallback)
            {
                values[input.Name] = fallback;
            }
            else
            {
                return null;
            }
        }

        return values;
    }
}

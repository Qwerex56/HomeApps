using System.Text.Json;
using Jarvis.Domain.Automations;

namespace Jarvis.Application.Automations;

/// <summary>automations §4: a scene's block against the parameters the called automation asks for now.</summary>
internal static class SceneParameters
{
    /// <summary>The names that do not fit: unknown ones, required ones left out and written values of the wrong kind.</summary>
    public static IEnumerable<string> Problems(ManualTriggerConfig manual, AutomationCallConfig call)
    {
        var declared = manual.Inputs ?? [];
        var given = call.Inputs is { ValueKind: JsonValueKind.Object } inputs
            ? inputs.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Null).ToDictionary(p => p.Name, p => p.Value)
            : [];
        foreach (var (name, value) in given)
        {
            var parameter = declared.FirstOrDefault(i => i.Name == name);
            var written = value.ValueKind != JsonValueKind.String || !ExpressionParser.HasExpression(value.GetString());
            if (parameter is null || (written && !parameter.Accepts(value)))
            {
                yield return name;
            }
        }

        foreach (var parameter in declared.Where(i => i.Default is not { ValueKind: not JsonValueKind.Null } && !given.ContainsKey(i.Name)))
        {
            yield return parameter.Name;
        }
    }

    public static bool Fit(ManualTriggerConfig manual, AutomationCallConfig call) => !Problems(manual, call).Any();
}

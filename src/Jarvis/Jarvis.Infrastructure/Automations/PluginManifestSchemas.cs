using System.Text.Json;

namespace Jarvis.Infrastructure.Automations;

/// <summary><c>events.schemas</c> of a plugin's manifest by message type; only entries with a <c>data</c> object.</summary>
internal static class PluginManifestSchemas
{
    public static Dictionary<string, JsonElement> Of(JsonElement manifest)
    {
        var found = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (manifest.ValueKind != JsonValueKind.Object || !manifest.TryGetProperty("events", out var events)
            || events.ValueKind != JsonValueKind.Object || !events.TryGetProperty("schemas", out var schemas)
            || schemas.ValueKind != JsonValueKind.Array)
        {
            return found;
        }

        foreach (var schema in schemas.EnumerateArray())
        {
            if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
                && schema.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            {
                found[type.GetString()!] = schema;
            }
        }

        return found;
    }
}

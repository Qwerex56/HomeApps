using System.Text.Json;

namespace Jarvis.Application.Automations;

/// <param name="Group"><c>device</c>, <c>addon</c>, <c>plugin</c> or <c>core</c>.</param>
/// <param name="OutputSchema">The JSON Schema of the answer, as the tool declares it.</param>
/// <param name="SampleSchema">Else the shape of a sample taken from this version of the source.</param>
/// <param name="Account">May be used on the person's own account (an add-on tool).</param>
public sealed record CatalogAction(
    string Tool, string Title, string? Description, string Group, string Source, JsonElement InputSchema, bool ReadOnly,
    bool NeedsConfirmation, bool Account,
    JsonElement? OutputSchema = null, string? SourceVersion = null, JsonElement? SampleSchema = null);

using System.Text.Json;

namespace Jarvis.Application.Automations;

public sealed record SampleSchemaView(string Tool, string SourceVersion, JsonElement OutputSchema);

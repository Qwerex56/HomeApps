using System.Text.Json;

namespace Jarvis.Api.Requests;

public sealed record RunAutomationRequest(IReadOnlyDictionary<string, JsonElement>? Inputs = null);

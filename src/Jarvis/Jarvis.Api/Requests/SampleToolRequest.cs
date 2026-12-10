using System.Text.Json;

namespace Jarvis.Api.Requests;

public sealed record SampleToolRequest(Guid? HouseholdId, string Tool, JsonElement? Args = null);

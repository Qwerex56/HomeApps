using System.Text.Json;

namespace HomeMix.Api.Requests;

/// <summary><c>events.publish</c> from the bridge (household-events 2.8).</summary>
public sealed record PublishAddonEventRequest(string Type, string Summary, JsonElement? Data);

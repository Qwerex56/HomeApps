using HomeMix.Domain.Manifests;

namespace HomeMix.Domain.Tests;

/// <summary>homemix.json <c>tools[].output</c> (the MCP <c>outputSchema</c>) takes nested data up to three levels, and no more.</summary>
public sealed class ToolOutputDepthTests
{
    private const string Permissions = """ "permissions": [{ "id": "stats", "minRole": "Admin" }]""";

    private static string Tool(string output) => Manifests.Valid(capabilities: """["storage.household", "storage.user"]""", extra: $$"""
        "jarvis": true, {{Permissions}},
        "tools": [ { "name": "stats", "description": "Shows stats.", "collection": "stats", "action": "list", "permission": "stats", "output": {{output}} } ]
        """);

    [Fact]
    public void A_declared_output_keeps_nested_objects_and_list_items()
    {
        var manifest = AddonManifestParser.Parse(Tool("""
            { "total": { "type": "integer" }, "rooms": { "type": "array", "items": { "type": "object", "properties": { "name": { "type": "string" } } } } }
            """)).Value;

        var output = Assert.Single(manifest.Tools).Output!;
        Assert.Equal("integer", output["total"].Type);
        Assert.Equal("name", output["rooms"].Items!.Properties!.Keys.Single());
    }

    [Fact]
    public void An_output_four_levels_deep_is_refused()
    {
        var parsed = AddonManifestParser.Parse(Tool("""
            { "a": { "type": "object", "properties": { "b": { "type": "object", "properties": { "c": { "type": "object", "properties": { "d": { "type": "string" } } } } } } } }
            """));

        Assert.True(parsed.IsFailed);
    }
}

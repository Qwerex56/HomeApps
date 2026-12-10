using HomeApps.BuildingBlocks.Testing;

namespace HomeMix.Api.Tests;

/// <summary>automations 2.26: a tool with a declared <c>output</c> offers its schema and answers with structured content.</summary>
public sealed class McpOutputTests(HomeMixApiFactory api) : IClassFixture<HomeMixApiFactory>
{
    private static readonly object Consent = new { capabilities = new[] { "storage.household" }, jarvis = true };

    [Fact]
    public async Task A_described_tool_has_an_output_schema_and_structured_content()
    {
        var admin = Guid.NewGuid();
        using var admins = api.SignedIn(admin);
        var zip = AddonZip.Create(AddonZip.Manifest(id: "shelf", capabilities: """["storage.household"]""", extra: """
              "jarvis": true,
              "tools": [
                { "name": "add", "description": "Adds.", "collection": "books", "action": "add",
                  "fields": { "title": { "type": "string" } }, "output": { "title": { "type": "string" } } },
                { "name": "all", "description": "Lists.", "collection": "books", "action": "list",
                  "output": { "title": { "type": "string" } } },
                { "name": "plain", "description": "Lists.", "collection": "books", "action": "list" }
              ]
            """));
        await admins.InstalledInAsync(api.Household(admin), zip, Consent);
        await using var mcp = await McpTestClient.ConnectAsync(api.Assistant(admin));

        var tools = (await mcp.ListToolsAsync()).ToDictionary(t => t.Name, t => t.ProtocolTool);
        var added = await mcp.CallToolAsync("shelf_add", new Dictionary<string, object?> { ["title"] = "Lalka" });
        var listed = await mcp.CallToolAsync("shelf_all");
        var plain = await mcp.CallToolAsync("shelf_plain");

        Assert.Contains("\"items\"", tools["shelf_all"].OutputSchema!.Value.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("\"key\"", tools["shelf_add"].OutputSchema!.Value.GetRawText(), StringComparison.Ordinal);
        Assert.Null(tools["shelf_plain"].OutputSchema);
        Assert.Equal("Lalka", added.StructuredContent!.Value.GetProperty("title").GetString());
        Assert.Equal("Lalka", listed.StructuredContent!.Value.GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Null(plain.StructuredContent);
    }
}

using HomeMix.Domain.Manifests;

namespace HomeMix.Domain.Tests;

/// <summary>homemix.json: nested <c>events.publishes[].data</c> and <c>tools[].output</c> are read up to three levels deep (A5, D6).</summary>
public sealed class DataFieldsDepthTests
{
    private static string Manifest(string events) =>
        $$"""
        { "homemixVersion": 1, "id": "timer", "version": "1.0.0", "requires": { "homeApps": "2.3.0" },
          "name": { "pl": "Timer" }, "entry": "index.html", "events": { "publishes": [ { "type": "timer.done", "title": { "pl": "Koniec" }, "data": {{events}} } ] } }
        """;

    [Fact]
    public void Three_levels_of_nested_data_are_read_with_their_names_and_types()
    {
        const string data = """
            { "room": { "type": "object", "properties": { "floor": { "type": "object", "properties": { "name": { "type": "string" } } } } },
              "rows": { "type": "array", "items": { "type": "object", "properties": { "label": { "type": "string" } } } } }
            """;

        var manifest = AddonManifestParser.Parse(Manifest(data)).Value;

        var published = Assert.Single(manifest.Events!.Publishes).Data;
        var name = published["room"].Properties!["floor"].Properties!["name"];
        Assert.Equal("string", name.Type);
        Assert.Equal("label", published["rows"].Items!.Properties!.Keys.Single());
    }

    [Fact]
    public void A_fourth_level_of_nested_data_is_refused()
    {
        const string data = """
            { "room": { "type": "object", "properties": { "floor": { "type": "object", "properties": {
                "wing": { "type": "object", "properties": { "name": { "type": "string" } } } } } } } }
            """;

        var parsed = AddonManifestParser.Parse(Manifest(data));

        Assert.True(parsed.IsFailed);
        Assert.Contains(parsed.Errors, e => e.Message.Contains("at most 3 levels deep", StringComparison.Ordinal));
    }

    [Fact]
    public void A_field_without_a_type_inside_nested_data_is_refused()
    {
        const string data = """{ "room": { "type": "object", "properties": { "floor": { "description": "no type" } } } }""";

        Assert.True(AddonManifestParser.Parse(Manifest(data)).IsFailed);
    }
}

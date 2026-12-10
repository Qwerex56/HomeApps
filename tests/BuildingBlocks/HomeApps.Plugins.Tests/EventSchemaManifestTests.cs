using HomeApps.Contracts.Households;
using HomeApps.Plugins.Manifest;

namespace HomeApps.Plugins.Tests;

public sealed class EventSchemaManifestTests
{
    private static readonly LocalizedText Title = new("Ktoś wyszedł", "Someone left");

    private static PluginManifest With(Type message, PluginField field) => TestManifests.Valid with
    {
        Events = new PluginEvents([typeof(MemberLeft)], [])
        {
            Schemas = [new PluginEventSchema(message, Title, new Dictionary<string, PluginField> { ["a"] = field })],
        },
    };

    private static PluginField Nested(int levels) => levels == 1
        ? new PluginField("string")
        : new PluginField("object", Properties: new Dictionary<string, PluginField> { ["b"] = Nested(levels - 1) });

    [Fact]
    public void Three_levels_are_valid_and_reach_the_document()
    {
        var manifest = With(typeof(MemberLeft), Nested(3));

        Assert.Empty(PluginManifestValidator.Validate(manifest));
        var schema = Assert.Single(PluginManifestDocument.From(manifest).Events.Schemas!);
        Assert.Equal(typeof(MemberLeft).FullName, schema.Type);
        Assert.Equal("object", schema.Data["a"].Type);
    }

    [Fact]
    public void A_fourth_level_is_refused() => Assert.NotEmpty(PluginManifestValidator.Validate(With(typeof(MemberLeft), Nested(4))));

    [Fact]
    public void A_message_that_is_not_published_is_refused() =>
        Assert.NotEmpty(PluginManifestValidator.Validate(With(typeof(string), Nested(1))));

    [Fact]
    public void Without_schemas_the_document_has_none() => Assert.Null(PluginManifestDocument.From(TestManifests.Valid).Events.Schemas);
}

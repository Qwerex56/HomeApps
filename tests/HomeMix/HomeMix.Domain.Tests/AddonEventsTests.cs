using HomeMix.Domain.Installations;
using HomeMix.Domain.Manifests;
using HomeMix.Domain.Packages;

namespace HomeMix.Domain.Tests;

public sealed class AddonEventsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private static string Manifest(string version, string events) =>
        $$"""
        { "homemixVersion": 1, "id": "timer", "version": "{{version}}", "requires": { "homeApps": "2.3.0" },
          "name": { "pl": "Timer" }, "entry": "index.html"{{events}} }
        """;

    private static AddonPackage Package(string version, string events, char sha) =>
        AddonPackage.Create(
            new string(sha, 64), Manifest(version, events), [new PackageFile("homemix.json", 100), new PackageFile("index.html", 10)],
            1024, null, null, Guid.NewGuid(), Now).Value;

    private const string Events = """
        , "events": { "publishes": [ { "type": "timer.done", "title": { "pl": "Koniec" }, "data": { "minutes": { "type": "integer" } } } ],
          "listens": [ "devices:device.event.button" ] }
        """;

    [Fact]
    public void Events_are_read()
    {
        var manifest = AddonManifestParser.Parse(Manifest("1.0.0", Events)).Value;

        Assert.Equal(["timer.done"], manifest.PublishedEvents());
        Assert.Equal(["devices:device.event.button"], manifest.ListenedEvents());
    }

    [Theory]
    [InlineData(""", "events": { "publishes": [ { "type": "Bad Type", "title": { "pl": "x" } } ] }""")]
    [InlineData(""", "events": { "publishes": [ { "type": "a" } ] }""")]
    [InlineData(""", "events": { "listens": [ "no-colon" ] }""")]
    public void Bad_events_are_refused(string events) => Assert.True(AddonManifestParser.Parse(Manifest("1.0.0", events)).IsFailed);

    [Fact]
    public void An_update_that_adds_events_needs_a_new_consent()
    {
        var installation = Installation.Install(
            Package("1.0.0", string.Empty, 'a'), InstallTarget.User(Guid.NewGuid()), new Consent([], [], false), Guid.NewGuid(), Now).Value;
        var next = Package("1.1.0", Events, 'b');

        Assert.True(installation.Update(next, null, Guid.NewGuid(), Now).IsFailed);

        var consent = new Consent([], [], false) { Publishes = ["timer.done"], Listens = ["devices:device.event.button"] };
        Assert.True(installation.Update(next, consent, Guid.NewGuid(), Now).IsSuccess);
        Assert.Equal(["timer.done"], installation.DeclaredPublishEvents);
        Assert.Equal(["devices:device.event.button"], installation.DeclaredListenEvents);
    }
}

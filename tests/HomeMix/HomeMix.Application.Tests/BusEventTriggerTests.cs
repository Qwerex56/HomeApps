using System.Text;
using System.Text.Json;
using HomeApps.Contracts.HomeMix;
using HomeApps.Contracts.Notifications;
using HomeMix.Application.Events;
using HomeMix.Application.Triggers;
using HomeMix.Domain.Installations;
using HomeMix.Domain.Packages;
using HomeMix.Domain.Triggers;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeMix.Application.Tests;

public sealed class BusEventTriggerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Adam = Guid.NewGuid();
    private static readonly Guid HouseholdId = Guid.NewGuid();

    private const string Manifest = """
        {
          "homemixVersion": 1, "id": "nasluch", "version": "1.0.0", "requires": { "homeApps": "2.3.0" },
          "name": { "pl": "Nasłuch" }, "entry": "index.html",
          "events": { "publishes": [ { "type": "heard", "title": { "pl": "Usłyszano" } } ], "listens": ["devices:device.event.button"] },
          "triggers": [ { "on": "bus", "source": "devices", "type": "device.event.button", "script": "triggers/heard.js" } ]
        }
        """;

    private static readonly AddonPackage Package = AddonPackage.Create(
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Manifest))), Manifest,
        [new PackageFile("homemix.json", 100), new PackageFile("index.html", 10), new PackageFile("triggers/heard.js", 10)],
        1024, null, null, Adam, Now).Value;

    private readonly FakeTriggerScripts _scripts = new();
    private readonly FakeTriggerStates _states = new();
    private readonly TriggerBus _bus = new();
    private readonly ClockAt _time = new(Now);

    private static Installation Install(InstallTarget target) => Installation.Install(
        Package, target,
        new Consent([], [], false) { Publishes = [.. Package.Manifest.PublishedEvents()], Listens = [.. Package.Manifest.ListenedEvents()] }, Adam, Now).Value;

    private TriggerDispatcher Dispatcher(Installation installation, params Guid[] admins) => new(
        new TriggerInstallations(installation), new TriggerPackages(Package), FakeBlocks.Blocklist(), _states, _scripts, new FakeAdmins(admins),
        new TriggerRunLimiter(_time), _bus, new CountingUnitOfWork(), _time, NullLogger<TriggerDispatcher>.Instance);

    private static BusEventTriggerOccurrence Event(bool household, Guid id, string visibility = "Member", string source = "devices") => new(
        Guid.NewGuid(), household, household ? id : null, household ? null : id, source, "device.event.button", "Przycisk", visibility, null, Now);

    [Fact]
    public async Task A_household_add_on_hears_its_household_while_the_installer_is_an_admin()
    {
        var installation = Install(InstallTarget.Household(HouseholdId));

        await Dispatcher(installation, Adam).DispatchAsync(Event(true, HouseholdId), CancellationToken.None);
        Assert.Single(_scripts.Runs);

        await Dispatcher(installation).DispatchAsync(Event(true, HouseholdId), CancellationToken.None);
        await Dispatcher(installation, Adam).DispatchAsync(Event(true, HouseholdId, "OwnerOnly"), CancellationToken.None);
        await Dispatcher(installation, Adam).DispatchAsync(Event(true, Guid.NewGuid()), CancellationToken.None);
        await Dispatcher(installation, Adam).DispatchAsync(Event(true, HouseholdId, source: "chat"), CancellationToken.None);
        Assert.Single(_scripts.Runs);
    }

    [Fact]
    public async Task An_account_add_on_hears_its_owners_events_and_the_owner_is_told_when_it_fails()
    {
        var installation = Install(InstallTarget.User(Adam));
        var dispatcher = Dispatcher(installation);
        _scripts.Fails = "boom";

        await dispatcher.DispatchAsync(Event(false, Guid.NewGuid(), "OwnerOnly"), CancellationToken.None);
        Assert.Empty(_scripts.Runs);
        for (var i = 0; i < TriggerState.MaxFailures; i++)
        {
            await dispatcher.DispatchAsync(Event(false, Adam, "OwnerOnly"), CancellationToken.None);
        }

        var notice = Assert.IsType<NotificationRequested>(Assert.Single(_bus.Published));
        Assert.Equal([Adam], notice.UserIds);
        Assert.Null(notice.HouseholdId);
    }

    [Fact]
    public async Task An_add_on_hears_only_the_events_it_was_granted()
    {
        var installation = Install(InstallTarget.Household(HouseholdId));
        var ungranted = new BusEventTriggerOccurrence(Guid.NewGuid(), true, HouseholdId, null, "devices", "other.type", "Coś", "Member", null, Now);

        await Dispatcher(installation, Adam).DispatchAsync(ungranted, CancellationToken.None);

        Assert.Empty(_scripts.Runs);
    }

    [Fact]
    public async Task An_add_on_does_not_run_its_own_bus_trigger_on_its_own_event()
    {
        const string selfManifest = """
            {
              "homemixVersion": 1, "id": "nasluch", "version": "1.0.0", "requires": { "homeApps": "2.3.0" },
              "name": { "pl": "Nasłuch" }, "entry": "index.html",
              "events": { "publishes": [ { "type": "heard", "title": { "pl": "Usłyszano" } } ], "listens": ["nasluch:heard"] },
              "triggers": [ { "on": "bus", "source": "nasluch", "type": "heard", "script": "triggers/heard.js" } ]
            }
            """;
        var selfPackage = AddonPackage.Create(
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(selfManifest))), selfManifest,
            [new PackageFile("homemix.json", 100), new PackageFile("index.html", 10), new PackageFile("triggers/heard.js", 10)],
            1024, null, null, Adam, Now).Value;
        var installation = Installation.Install(
            selfPackage, InstallTarget.Household(HouseholdId),
            new Consent([], [], false) { Publishes = ["heard"], Listens = ["nasluch:heard"] }, Adam, Now).Value;
        var dispatcher = new TriggerDispatcher(
            new TriggerInstallations(installation), new TriggerPackages(selfPackage), FakeBlocks.Blocklist(), _states, _scripts, new FakeAdmins(Adam),
            new TriggerRunLimiter(_time), _bus, new CountingUnitOfWork(), _time, NullLogger<TriggerDispatcher>.Instance);
        var own = new BusEventTriggerOccurrence(Guid.NewGuid(), true, HouseholdId, null, "nasluch", "heard", "Coś", "Member", null, Now);

        await dispatcher.DispatchAsync(own, CancellationToken.None);

        Assert.Empty(_scripts.Runs);
    }

    [Fact]
    public async Task A_chain_of_events_stops_at_the_third_hop()
    {
        var dispatcher = Dispatcher(Install(InstallTarget.User(Adam)));

        await dispatcher.DispatchAsync(Event(false, Adam, "OwnerOnly") with { CorrelationDepth = 2 }, CancellationToken.None);
        await dispatcher.DispatchAsync(Event(false, Adam, "OwnerOnly") with { CorrelationDepth = 3 }, CancellationToken.None);

        Assert.Equal(2, Assert.Single(_scripts.Runs).BusEvent!.CorrelationDepth);
    }

    [Fact]
    public async Task The_publisher_takes_declared_types_within_the_limit()
    {
        var installation = Install(InstallTarget.User(Adam));
        var publisher = new AddonEventPublisher(new AddonEventLimiter(_time), _bus, _time);

        Assert.True((await publisher.PublishAsync(installation, Adam, "other", "x", null, 0, CancellationToken.None)).IsFailed);
        Assert.True((await publisher.PublishAsync(installation, Adam, "heard", "", null, 0, CancellationToken.None)).IsFailed);
        Assert.True((await publisher.PublishAsync(installation, Adam, "heard", "x", JsonElement.Parse("[1]"), 0, CancellationToken.None)).IsFailed);
        for (var i = 0; i < AddonEventLimiter.PerMinute; i++)
        {
            Assert.True((await publisher.PublishAsync(installation, Adam, "heard", "x", null, 0, CancellationToken.None)).IsSuccess);
        }

        var limited = await publisher.PublishAsync(installation, Adam, "heard", "x", null, 0, CancellationToken.None);
        Assert.Equal(60, limited.Errors[0].Metadata[AddonEventErrors.RetryAfterKey]);
        Assert.Equal(AddonEventLimiter.PerMinute, _bus.Published.OfType<AddonEventPublished>().Count());
        _time.Now += TimeSpan.FromMinutes(1);
        Assert.True((await publisher.PublishAsync(installation, Adam, "heard", "x", null, 0, CancellationToken.None)).IsSuccess);
    }
}

using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.HomeMix;
using HomeApps.Contracts.Households;
using HomeMix.Application.Blocks;
using HomeMix.Application.Events;
using HomeMix.Application.Events.PublishAddonEvent;
using HomeMix.Domain.Installations;
using HomeMix.Domain.Packages;
using Microsoft.Extensions.Options;

namespace HomeMix.Application.Tests;

public sealed class PublishAddonEventHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid HouseholdId = Guid.NewGuid();

    private const string Manifest = """
        {
          "homemixVersion": 1, "id": "echo", "version": "1.0.0", "requires": { "homeApps": "2.3.0" },
          "name": { "pl": "Echo" }, "entry": "index.html",
          "events": { "publishes": [ { "type": "heard", "title": { "pl": "Usłyszano" } } ] }
        }
        """;

    private static readonly AddonPackage Package = AddonPackage.Create(
        new string('a', 64), Manifest, [new PackageFile("homemix.json", 100), new PackageFile("index.html", 10)],
        1024, null, null, Me, Now).Value;

    private readonly TriggerBus _bus = new();

    private static Installation Install(InstallTarget target) =>
        Installation.Install(Package, target, new Consent([], [], false) { Publishes = ["heard"] }, Me, Now).Value;

    private async Task<string?> PublishAsync(Installation installation, HouseholdRole? role, Guid? id = null, bool blocked = false)
    {
        var options = new HomeMixOptions();
        if (blocked)
        {
            options.Blocked.Add("echo");
        }

        var time = new ClockAt(Now);
        var handler = new PublishAddonEventHandler(
            new FakeInstallations(installation), new FakeRoles(role), new Blocklist(new FakeBlocks(), Options.Create(options)),
            new FakeUser(Me), new AddonEventPublisher(new AddonEventLimiter(time), _bus, time));
        var result = await handler.Handle(
            new PublishAddonEventCommand(id ?? installation.Id, "heard", "Coś", null), CancellationToken.None);
        return result.IsSuccess ? null : Assert.IsType<AppError>(result.Errors[0], exactMatch: false).Code;
    }

    [Theory]
    [InlineData(HouseholdRole.Owner, null)]
    [InlineData(HouseholdRole.Admin, null)]
    [InlineData(HouseholdRole.Member, null)]
    [InlineData(HouseholdRole.Guest, "homemix.forbidden")]
    [InlineData(null, "homemix.not_found")]
    public async Task A_households_events_are_announced_by_members_and_up(HouseholdRole? role, string? code)
    {
        Assert.Equal(code, await PublishAsync(Install(InstallTarget.Household(HouseholdId)), role));
        Assert.Equal(code is null ? 1 : 0, _bus.Published.Count);
    }

    [Fact]
    public async Task An_account_add_on_is_its_owners_only()
    {
        Assert.Null(await PublishAsync(Install(InstallTarget.User(Me)), null));
        Assert.Equal("homemix.not_found", await PublishAsync(Install(InstallTarget.User(Guid.NewGuid())), null));
        Assert.Single(_bus.Published);
    }

    [Fact]
    public async Task A_missing_removed_or_blocked_installation_is_not_found()
    {
        var installation = Install(InstallTarget.User(Me));
        Assert.Equal("homemix.not_found", await PublishAsync(installation, null, id: Guid.NewGuid()));
        Assert.Equal("homemix.not_found", await PublishAsync(installation, null, blocked: true));
        installation.Remove(Me, Now);
        Assert.Equal("homemix.not_found", await PublishAsync(installation, null));
        Assert.Empty(_bus.Published);
    }
}

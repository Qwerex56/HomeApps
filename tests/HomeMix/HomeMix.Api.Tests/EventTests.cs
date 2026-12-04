using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using FluentResults;
using HomeApps.Contracts.Events;
using HomeMix.Application.Abstractions;
using HomeMix.Application.Events;
using HomeMix.Application.Triggers;
using MassTransit;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using HomeApps.Contracts.Households;

namespace HomeMix.Api.Tests;

/// <summary>household-events S3: an add-on announces and hears events of the bus.</summary>
public sealed class EventTests(HomeMixApiFactory api) : IClassFixture<HomeMixApiFactory>
{
    private const string Events = """
        "events": { "publishes": [ { "type": "heard", "title": { "pl": "Usłyszano" } } ] }
        """;

    private const string Listening = """
        "events": { "publishes": [ { "type": "heard", "title": { "pl": "Usłyszano" } } ], "listens": ["devices:device.event.button"] },
        "triggers": [ { "on": "bus", "source": "devices", "type": "device.event.button", "script": "triggers/heard.js" } ]
        """;

    private static byte[] Zip(string version, string extra, string id = "echo") => AddonZip.Create(
        AddonZip.Manifest(id: id, version: version, extra: extra),
        ("index.html", AddonZip.Index), ("triggers/heard.js", "export default async function () {}"));

    private static object Consent(params string[] listens) =>
        new { capabilities = new[] { "storage.household" }, network = Array.Empty<string>(), jarvis = false, publishes = new[] { "heard" }, listens };

    private static Task<HttpResponseMessage> PublishAsync(HttpClient client, Guid installation, string type = "heard") =>
        client.PostAsJsonAsync($"/homemix/api/v1/v1/installations/{installation}/events", new { type, summary = "Coś" });

    [Fact]
    public async Task Only_declared_events_are_taken_and_sixty_a_minute()
    {
        var admin = Guid.NewGuid();
        var household = api.Household(admin);
        using var admins = api.SignedIn(admin);
        var id = await admins.InstalledInAsync(household, Zip("1.0.0", Events), Consent());

        using var undeclared = await PublishAsync(admins, id, "other");
        Assert.Equal(HttpStatusCode.BadRequest, undeclared.StatusCode);
        Assert.Equal("homemix.undeclared_event", await undeclared.CodeAsync());

        for (var i = 0; i < AddonEventLimiter.PerMinute; i++)
        {
            using var taken = await PublishAsync(admins, id);
            Assert.Equal(HttpStatusCode.Accepted, taken.StatusCode);
        }

        using var limited = await PublishAsync(admins, id);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("rate_limited", await limited.CodeAsync());
        Assert.NotNull(limited.Headers.RetryAfter);
    }

    [Fact]
    public async Task Members_and_their_assistant_announce_but_guests_and_strangers_do_not()
    {
        var admin = Guid.NewGuid();
        var member = Guid.NewGuid();
        var guest = Guid.NewGuid();
        var household = api.Household(admin);
        api.Households.Set(household, member, HouseholdRole.Member);
        api.Households.Set(household, guest, HouseholdRole.Guest);
        using var admins = api.SignedIn(admin);
        var id = await admins.InstalledInAsync(household, Zip("1.0.0", Events, "echo5"), Consent());

        using var anonymous = api.CreateClient();
        using var guests = api.SignedIn(guest);
        using var strangers = api.SignedIn(Guid.NewGuid());
        using var assistant = api.Assistant(member);
        using var unsigned = await PublishAsync(anonymous, id);
        using var forbidden = await PublishAsync(guests, id);
        using var outsider = await PublishAsync(strangers, id);
        using var assisted = await PublishAsync(assistant, id);

        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal("homemix.forbidden", await forbidden.CodeAsync());
        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
        Assert.Equal("homemix.not_found", await outsider.CodeAsync());
        Assert.Equal(HttpStatusCode.Accepted, assisted.StatusCode);
    }

    [Fact]
    public async Task Another_persons_removed_or_blocked_installation_is_not_found()
    {
        var admin = Guid.NewGuid();
        var household = api.Household(admin);
        using var admins = api.SignedIn(admin);
        using var onAccount = await admins.PostAsJsonAsync(
            "/homemix/api/v1/me/installations", new { sha256 = await admins.PackageAsync(Zip("1.0.0", Events, "echo6")), consent = Consent() });
        onAccount.EnsureSuccessStatusCode();
        var mine = (await onAccount.ReadJsonAsync()).GetProperty("id").GetGuid();
        var removed = await admins.InstalledInAsync(household, Zip("1.0.0", Events, "echo7"), Consent());
        var blocked = await admins.InstalledInAsync(household, Zip("1.0.0", Events, "echo8"), Consent());
        (await admins.DeleteAsync($"/homemix/api/v1/installations/{removed}")).EnsureSuccessStatusCode();
        using var owner = api.WithRole(Guid.NewGuid(), "Owner");
        (await owner.PutAsJsonAsync("/homemix/api/v1/admin/blocks/echo8", new { reason = "no" })).EnsureSuccessStatusCode();

        using var others = api.SignedIn(Guid.NewGuid());
        using var theirs = await PublishAsync(others, mine);
        using var gone = await PublishAsync(admins, removed);
        using var stopped = await PublishAsync(admins, blocked);

        foreach (var response in new[] { theirs, gone, stopped })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("homemix.not_found", await response.CodeAsync());
        }
    }

    [Fact]
    public async Task An_update_that_listens_to_more_needs_a_new_consent()
    {
        var admin = Guid.NewGuid();
        var household = api.Household(admin);
        using var admins = api.SignedIn(admin);
        var id = await admins.InstalledInAsync(household, Zip("1.0.0", Events, "echo2"), Consent());
        var more = await admins.PackageAsync(Zip("1.1.0", Listening, "echo2"));

        using var refused = await admins.PutAsJsonAsync($"/homemix/api/v1/v1/installations/{id}", new { sha256 = more });
        using var accepted = await admins.PutAsJsonAsync($"/homemix/api/v1/v1/installations/{id}", new { sha256 = more, consent = Consent("devices:device.event.button") });

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("homemix.consent_required", await refused.CodeAsync());
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task A_recorded_bus_event_runs_the_bus_triggers_of_a_household_and_of_an_account()
    {
        var scripts = new RecordingScripts();
        var admin = Guid.NewGuid();
        await using var host = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ITriggerScripts>();
            services.AddSingleton<ITriggerScripts>(scripts);
            services.RemoveAll<IHouseholdAdmins>();
            services.AddSingleton<IHouseholdAdmins>(new Admins(admin));
        }));
        var household = api.Household(admin);
        using var admins = api.SignedIn(admin);
        var sha = await admins.PackageAsync(Zip("1.0.0", Listening, "echo3"));
        var consent = Consent("devices:device.event.button");
        using var inHousehold = await admins.InstallInAsync(household, sha, consent);
        using var onAccount = await admins.PostAsJsonAsync("/homemix/api/v1/me/installations", new { sha256 = sha, consent });
        inHousehold.EnsureSuccessStatusCode();
        onAccount.EnsureSuccessStatusCode();

        using var client = host.CreateClient();
        var bus = host.Services.GetRequiredService<IBus>();
        await bus.Publish(Recorded("Household", household, null));
        await bus.Publish(Recorded("Account", null, admin));

        for (var i = 0; i < 100 && scripts.Runs.Count < 2; i++)
        {
            await Task.Delay(100);
        }

        Assert.Equal(2, scripts.Runs.Count);
    }

    [Fact]
    public async Task The_catalog_is_for_the_jarvis_service_only()
    {
        var admin = Guid.NewGuid();
        var household = api.Household(admin);
        using var admins = api.SignedIn(admin);
        await admins.InstalledInAsync(household, Zip("1.0.0", Events, "echo4"), Consent());
        var url = $"/internal/v1/homemix/events/catalog?householdId={household}";

        using var anonymous = api.CreateClient();
        using var refused = await anonymous.GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

        anonymous.DefaultRequestHeaders.Add("X-Client-Id", "jarvis-service");
        anonymous.DefaultRequestHeaders.Add("X-Client-Secret", "development-only-jarvis-secret-0123456789");
        var catalog = await anonymous.GetFromJsonAsync<System.Text.Json.JsonElement>(url);
        Assert.Equal("heard", Assert.Single(catalog.EnumerateArray()).GetProperty("type").GetString());
    }

    private static BusEventRecorded Recorded(string scope, Guid? household, Guid? user) => new(
        Guid.CreateVersion7(), scope, household, user, "devices", "device.event.button", "Przycisk",
        scope == "Household" ? "Member" : "OwnerOnly", false, DateTimeOffset.UtcNow, null, null, 0);

    private sealed class RecordingScripts : ITriggerScripts
    {
        public ConcurrentQueue<TriggerRun> Runs { get; } = new();

        public Task<Result> RunAsync(TriggerRun run, CancellationToken cancellationToken)
        {
            Runs.Enqueue(run);
            return Task.FromResult(Result.Ok());
        }
    }

    private sealed class Admins(Guid admin) : IHouseholdAdmins
    {
        public Task<IReadOnlyList<Guid>> GetAdminIdsAsync(Guid householdId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([admin]);
    }
}

using System.Net;
using HomeApps.BuildingBlocks.Testing;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Settings;
using Jarvis.Infrastructure.Brain;
using Jarvis.Infrastructure.Events;
using Jarvis.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jarvis.Api.Tests;

/// <summary>jarvis-model-per-scope stage 1: the chain of models, the fallback in the brain and the address guard.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class ScopedModelTests(JarvisFactory factory)
{
    private static readonly FixedTime Time = new(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));

    private readonly Guid _person = Guid.NewGuid();
    private readonly Guid _household = Guid.NewGuid();

    [Fact]
    public async Task A_private_talk_is_the_account_model_then_the_server()
    {
        await SaveAccountAsync(_person);

        var chain = await ResolveAsync(_person, null);

        Assert.Equal([ScopeKind.Account, ScopeKind.Server], chain.Select(t => t.Kind));
        Assert.True(chain[^1].IsFinalHop);
        Assert.False(chain[0].IsFinalHop);
    }

    [Fact]
    public async Task A_household_talk_is_household_then_account_then_server_and_the_early_links_wait_at_most_10_seconds()
    {
        factory.Roles.Set[(_household, _person)] = HouseholdRole.Member;
        await SaveHouseholdAsync(_household, onlyHousehold: false, timeoutSeconds: 60);
        await SaveAccountAsync(_person);

        var chain = await ResolveAsync(_person, _household);

        Assert.Equal([ScopeKind.Household, ScopeKind.Account, ScopeKind.Server], chain.Select(t => t.Kind));
        Assert.All(chain.Take(2), t => Assert.Equal(TimeSpan.FromSeconds(10), t.Timeout));
    }

    [Fact]
    public async Task Without_membership_the_households_model_and_its_only_household_flag_are_ignored()
    {
        await SaveHouseholdAsync(_household, onlyHousehold: true);
        await SaveAccountAsync(_person);

        var chain = await ResolveAsync(_person, _household);

        Assert.Equal([ScopeKind.Account, ScopeKind.Server], chain.Select(t => t.Kind));
    }

    [Fact]
    public async Task The_only_household_flag_skips_the_account_model()
    {
        factory.Roles.Set[(_household, _person)] = HouseholdRole.Member;
        await SaveHouseholdAsync(_household, onlyHousehold: true);
        await SaveAccountAsync(_person);

        var chain = await ResolveAsync(_person, _household);

        Assert.Equal([ScopeKind.Household, ScopeKind.Server], chain.Select(t => t.Kind));
    }

    [Fact]
    public async Task A_satellite_nobody_was_recognised_on_uses_the_household_and_never_an_account()
    {
        await SaveHouseholdAsync(_household, onlyHousehold: false);
        await SaveAccountAsync(_person);

        var chain = await ResolveAsync(_person, _household, anonymousSatellite: true);

        Assert.Equal([ScopeKind.Household, ScopeKind.Server], chain.Select(t => t.Kind));
    }

    [Fact]
    public async Task A_member_computer_counts_only_after_the_consent()
    {
        var owner = Guid.NewGuid();
        factory.Roles.Set[(_household, _person)] = HouseholdRole.Member;
        await Use(async db =>
        {
            var row = HouseholdLlmSettings.Create(_household, Time);
            row.RequestDesktopConsent(owner, _person, false, Time);
            db.HouseholdLlmSettings.Add(row);
            await db.SaveChangesAsync();
        });
        Assert.Equal([ScopeKind.Server], (await ResolveAsync(_person, _household)).Select(t => t.Kind));

        await Use(async db =>
        {
            var row = await db.HouseholdLlmSettings.FindAsync(_household);
            row!.DecideDesktopConsent(owner, true, Time);
            await db.SaveChangesAsync();
        });

        var chain = await ResolveAsync(_person, _household);
        Assert.Equal([ScopeKind.HouseholdDesktop, ScopeKind.Server], chain.Select(t => t.Kind));
        Assert.Equal(owner, chain[0].DesktopUserId);
    }

    [Fact]
    public async Task The_owners_switch_off_leaves_only_the_server()
    {
        await SaveAccountAsync(_person);
        await Use(async db =>
        {
            var row = new JarvisLlmSettings();
            row.SetAllowScopedModels(false);
            db.LlmSettings.Add(row);
            await db.SaveChangesAsync();
        });
        try
        {
            Assert.Equal([ScopeKind.Server], (await ResolveAsync(_person, null)).Select(t => t.Kind));
        }
        finally
        {
            await Use(async db =>
            {
                db.LlmSettings.RemoveRange(db.LlmSettings);
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task When_the_households_model_fails_before_any_word_the_server_answers_and_says_so()
    {
        var scoped = new FakeModel { Status = HttpStatusCode.InternalServerError };
        var server = new FakeModel([FakeModel.Text("Cześć.")]);

        var said = await RunAsync(scoped, server, [Target(ScopeKind.Household), Target(ScopeKind.Server)]);

        var finished = said.OfType<BrainFinished>().Single();
        Assert.Equal("Cześć.", finished.Text);
        Assert.Equal("Server", finished.ModelSource);
        Assert.Equal("Odpowiada model serwera, model domu jest niedostępny", finished.FallbackNote);
    }

    [Fact]
    public async Task The_first_model_that_answers_has_no_note()
    {
        var scoped = new FakeModel([FakeModel.Text("Z domu.")]);
        var server = new FakeModel();

        var said = await RunAsync(scoped, server, [Target(ScopeKind.Household), Target(ScopeKind.Server)]);

        var finished = said.OfType<BrainFinished>().Single();
        Assert.Equal("Household", finished.ModelSource);
        Assert.Null(finished.FallbackNote);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task After_the_first_turn_the_model_is_not_changed()
    {
        var scoped = new FakeModel([FakeModel.Call("c1", "todo_add_task", """{"title":"Mleko"}""")]) { StatusFromRequest = 2, Status = HttpStatusCode.InternalServerError };
        var server = new FakeModel([FakeModel.Text("Nie powinno.")]);

        var said = await RunAsync(scoped, server, [Target(ScopeKind.Household), Target(ScopeKind.Server)]);

        Assert.Equal(OpenAiChatBrain.Unavailable, said.OfType<BrainFinished>().Single().Text);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task A_desktop_that_is_not_connected_falls_back_at_once()
    {
        var server = new FakeModel([FakeModel.Text("Z serwera.")]);
        var desktop = Target(ScopeKind.AccountDesktop) with { DesktopUserId = _person };

        var said = await RunAsync(new FakeModel(), server, [desktop, Target(ScopeKind.Server)], new NoDesktopModelTunnel());

        Assert.Equal("Odpowiada model serwera, Twój komputer jest niedostępny", said.OfType<BrainFinished>().Single().FallbackNote);
    }

    [Theory]
    [InlineData("http://example.com/v1", false)]
    [InlineData("https://localhost/v1", false)]
    [InlineData("https://127.0.0.1/v1", false)]
    [InlineData("https://10.0.0.1/v1", false)]
    [InlineData("https://172.16.0.1/v1", false)]
    [InlineData("https://192.168.1.1/v1", false)]
    [InlineData("https://169.254.169.254/v1", false)]
    [InlineData("https://[::ffff:10.0.0.1]/v1", false)]
    public async Task The_guard_refuses_inner_addresses_even_with_dns(string url, bool allowed) =>
        Assert.Equal(allowed, await new SsrfGuard().AllowsWithDnsAsync(new Uri(url), new HashSet<string>(), new HashSet<IPAddress>(), CancellationToken.None));

    [Theory]
    [InlineData("https://host.docker.internal/v1")]
    [InlineData("https://169.254.169.254.nip.io/v1")]
    [InlineData("https://localhost.localdomain/v1")]
    public async Task The_guard_refuses_dns_names_that_point_inside_or_do_not_resolve(string url) =>
        Assert.False(await new SsrfGuard().AllowsWithDnsAsync(new Uri(url), new HashSet<string>(), new HashSet<IPAddress>(), CancellationToken.None));

    [Fact]
    public async Task The_guard_refuses_the_instances_own_host_and_address()
    {
        var guard = new SsrfGuard();

        Assert.False(await guard.AllowsWithDnsAsync(new Uri("https://homeapps.example/v1"), new HashSet<string> { "homeapps.example" }, new HashSet<IPAddress>(), CancellationToken.None));
        Assert.False(await guard.AllowsWithDnsAsync(new Uri("https://8.8.8.8/v1"), new HashSet<string>(), new HashSet<IPAddress> { IPAddress.Parse("8.8.8.8") }, CancellationToken.None));
        Assert.True(await guard.AllowsWithDnsAsync(new Uri("https://8.8.4.4/v1"), new HashSet<string>(), new HashSet<IPAddress> { IPAddress.Parse("8.8.8.8") }, CancellationToken.None));
    }

    [Fact]
    public async Task Connecting_to_an_inner_address_throws_the_ssrf_exception()
    {
        using var http = new HttpClient(new SocketsHttpHandler { ConnectCallback = SsrfGuard.ConnectAsync, AllowAutoRedirect = false });

        var failure = await Assert.ThrowsAnyAsync<HttpRequestException>(() => http.GetAsync(new Uri("https://127.0.0.1:9/v1")));

        Assert.True(SsrfBlockedException.IsBlocked(failure));
    }

    [Fact]
    public async Task The_daily_budget_counts_only_the_servers_model()
    {
        // Runs of an old day, so today's budget in this shared database stays as it was.
        var since = new DateTimeOffset(2019, 12, 31, 0, 0, 0, TimeSpan.Zero);
        await Use(async db =>
        {
            var repository = new RunRepository(db);
            var before = await repository.CostSinceAsync(since, CancellationToken.None);
            db.Runs.AddRange(Finished("Household", 100m), Finished("Server", 1m), Finished(null, 2m));
            await db.SaveChangesAsync();

            Assert.Equal(3m, await repository.CostSinceAsync(since, CancellationToken.None) - before);
        });
    }

    private static Jarvis.Domain.Runs.AssistantRun Finished(string? source, decimal cost)
    {
        var old = new FixedTime(new DateTimeOffset(2020, 1, 1, 10, 0, 0, TimeSpan.Zero));
        var run = Jarvis.Domain.Runs.AssistantRun.Start(Guid.NewGuid(), "app", null, null, "q", old);
        run.Finish("a", "m", cost, source, null, old);
        return run;
    }

    private static ResolvedModelTarget Target(ScopeKind kind) =>
        new(kind, "https://models.test/v1", "m-" + kind, null, TimeSpan.FromSeconds(5), null, kind == ScopeKind.Server);

    private async Task<List<BrainEvent>> RunAsync(FakeModel scoped, FakeModel server, IReadOnlyList<ResolvedModelTarget> chain, IDesktopModelTunnel? tunnel = null)
    {
        var brain = new OpenAiChatBrain(
            new StubHttpClients(name => name switch
            {
                OpenAiChatBrain.HttpClientName => new HttpClient(server),
                OpenAiChatBrain.ScopedHttpClientName => new HttpClient(scoped),
                _ => factory.CreateClient(),
            }),
            NullLoggerFactory.Instance,
            new FixedConnection(new OpenAiChatOptions { BaseUrl = "https://models.test/v1", Model = "m", GatewayUrl = "http://localhost/jarvis/mcp" }),
            NullLogger<OpenAiChatBrain>.Instance,
            tunnel);
        var said = new List<BrainEvent>();
        await foreach (var e in brain.RunAsync(new BrainRequest(Guid.NewGuid(), "system", "cześć", TestJwt.CreateToken(_person), chain), CancellationToken.None))
        {
            said.Add(e);
        }

        return said;
    }

    private async Task<IReadOnlyList<ResolvedModelTarget>> ResolveAsync(Guid user, Guid? household, bool anonymousSatellite = false)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IModelChainResolver>().ResolveAsync(user, household, anonymousSatellite, CancellationToken.None);
    }

    private Task SaveAccountAsync(Guid user) => Use(async db =>
    {
        var row = AccountLlmSettings.Create(user, Time);
        row.UseProvider("https://models.test/v1", "mine", 30, Time);
        db.AccountLlmSettings.Add(row);
        await db.SaveChangesAsync();
    });

    private Task SaveHouseholdAsync(Guid household, bool onlyHousehold, int timeoutSeconds = 10) => Use(async db =>
    {
        var row = HouseholdLlmSettings.Create(household, Time);
        row.UseProvider("https://models.test/v1", "home", timeoutSeconds, onlyHousehold, Time);
        db.HouseholdLlmSettings.Add(row);
        await db.SaveChangesAsync();
    });

    private async Task Use(Func<JarvisDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<JarvisDbContext>());
    }
}

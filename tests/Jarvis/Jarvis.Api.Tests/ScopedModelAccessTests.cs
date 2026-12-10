using System.Net;
using System.Net.Http.Json;
using HomeApps.Contracts.Accounts;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Accounts.ForgetUser;
using Jarvis.Domain.Settings;
using Jarvis.Infrastructure.Persistence;
using HomeApps.BuildingBlocks.Testing;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>jarvis-model-per-scope stage 2: the consumers that take a member's computer away, the consent race and the erase path.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class ScopedModelAccessTests(JarvisFactory factory)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private HttpClient As(Guid user, params string[] roles) => factory.CreateClient(TestJwt.CreateToken(user, null, roles));

    private static string HomeUrl(Guid home) => $"/jarvis/api/v1/households/{home}/llm-settings";

    /// <summary>A household whose owner picked <paramref name="member"/>'s computer and who approved it.</summary>
    private async Task<(Guid Home, Guid Owner, Guid Member)> BoundAsync()
    {
        var home = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var member = Guid.NewGuid();
        factory.Roles.Set[(home, owner)] = HouseholdRole.Owner;
        factory.Roles.Set[(home, member)] = HouseholdRole.Member;

        var picked = await As(owner).PutAsJsonAsync(HomeUrl(home), new { mode = "MemberDesktop", desktopUserId = member });
        Assert.Equal(HttpStatusCode.OK, picked.StatusCode);
        var approved = await As(member).PostAsJsonAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{home}", new { approve = true });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal(LlmMode.Desktop, (await ReadAsync(home))!.Mode);
        return (home, owner, member);
    }

    private async Task<HouseholdLlmSettings?> ReadAsync(Guid home)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<JarvisDbContext>().HouseholdLlmSettings
            .AsNoTracking().SingleOrDefaultAsync(s => s.HouseholdId == home);
    }

    /// <summary>The consumers run asynchronously: wait until the binding is gone (or fail after 15 s).</summary>
    private async Task WaitUntilReleasedAsync(Guid home)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while ((await ReadAsync(home))?.Mode == LlmMode.Desktop)
        {
            await Task.Delay(50, timeout.Token);
        }
    }

    [Fact]
    public async Task A_member_who_leaves_releases_the_household_binding()
    {
        var (home, _, member) = await BoundAsync();

        await factory.Services.GetRequiredService<IBus>().Publish(new MemberLeft(home, member, MemberLeftReason.Removed));

        await WaitUntilReleasedAsync(home);
        Assert.Equal(LlmMode.ServerDefault, (await ReadAsync(home))!.Mode);
    }

    [Fact]
    public async Task A_member_who_drops_to_guest_releases_the_binding_but_a_promotion_keeps_it()
    {
        var (home, _, member) = await BoundAsync();

        await factory.Services.GetRequiredService<IBus>().Publish(new MemberRoleChanged(home, member, HouseholdRole.Member, HouseholdRole.Admin));
        // Consumers of one endpoint handle messages in order: the archive below is handled after the promotion.
        var other = await BoundAsync();
        await factory.Services.GetRequiredService<IBus>().Publish(new HouseholdArchived(other.Home));
        await WaitUntilReleasedAsync(other.Home);
        Assert.Equal(LlmMode.Desktop, (await ReadAsync(home))!.Mode);

        await factory.Services.GetRequiredService<IBus>().Publish(new MemberRoleChanged(home, member, HouseholdRole.Member, HouseholdRole.Guest));
        await WaitUntilReleasedAsync(home);
        Assert.Equal(LlmMode.ServerDefault, (await ReadAsync(home))!.Mode);
    }

    [Fact]
    public async Task An_archived_household_releases_its_binding()
    {
        var (home, _, _) = await BoundAsync();

        await factory.Services.GetRequiredService<IBus>().Publish(new HouseholdArchived(home));

        await WaitUntilReleasedAsync(home);
        Assert.Equal(LlmMode.ServerDefault, (await ReadAsync(home))!.Mode);
    }

    [Fact]
    public async Task A_disabled_account_releases_every_household_that_picked_its_computer()
    {
        var (home, _, member) = await BoundAsync();

        await factory.Services.GetRequiredService<IBus>().Publish(new UserDisabled(member, BySelf: false));

        await WaitUntilReleasedAsync(home);
        Assert.Equal(LlmMode.ServerDefault, (await ReadAsync(home))!.Mode);
    }

    [Fact]
    public async Task A_decision_on_a_consent_that_was_meanwhile_given_to_someone_else_is_not_found()
    {
        var home = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        factory.Roles.Set[(home, owner)] = HouseholdRole.Owner;
        factory.Roles.Set[(home, first)] = HouseholdRole.Member;
        factory.Roles.Set[(home, second)] = HouseholdRole.Member;
        await As(owner).PutAsJsonAsync(HomeUrl(home), new { mode = "MemberDesktop", desktopUserId = first });
        await As(owner).PutAsJsonAsync(HomeUrl(home), new { mode = "MemberDesktop", desktopUserId = second });

        var late = await As(first).PostAsJsonAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{home}", new { approve = true });

        Assert.Equal(HttpStatusCode.NotFound, late.StatusCode);
        Assert.Contains("jarvis.consent_not_found", await late.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_test_with_a_desktop_mode_for_a_non_member_is_refused()
    {
        var home = Guid.NewGuid();
        var owner = Guid.NewGuid();
        factory.Roles.Set[(home, owner)] = HouseholdRole.Owner;

        var response = await As(owner).PostAsJsonAsync(HomeUrl(home) + "/test", new { mode = "MemberDesktop", desktopUserId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("jarvis.llm_desktop_member_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_account_test_against_an_address_inside_the_network_is_refused()
    {
        var person = Guid.NewGuid();

        var response = await As(person).PostAsJsonAsync("/jarvis/api/v1/account/llm-settings/test",
            new { mode = "ExternalProvider", baseUrl = "https://10.0.0.1/v1", model = "m", apiKey = "k" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("jarvis.llm_ssrf_blocked", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forgetting_a_person_calls_the_scoped_model_cleanup()
    {
        var cleanup = new RecordingCleanup();
        var handler = new ForgetUserHandler(
            new FakeRunRepository(), new DecideHandlerTests.NoConversations(), new FakePreApprovedToolStore(), new FakeBusEventRepository(),
            new FakeEventWebhookRepository(), new FakeAutomationRepository(), new FixedTime(Now), cleanup, new FakeCatalogSampleRepository());
        var person = Guid.NewGuid();

        var result = await handler.Handle(new ForgetUserCommand(person), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal([person], cleanup.Forgotten);
    }

    private sealed class RecordingCleanup : IScopedModelCleanup
    {
        public List<Guid> Forgotten { get; } = [];

        public Task ForgetUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            Forgotten.Add(userId);
            return Task.CompletedTask;
        }

        public Task ReleaseDesktopAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

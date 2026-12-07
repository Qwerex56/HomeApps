using System.Net.WebSockets;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeApps.BuildingBlocks.Testing;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Application.Abstractions;
using Jarvis.Domain.Settings;
using Jarvis.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>jarvis-model-per-scope stage 2: the settings API of households and accounts, the consent of a member's computer, the clean-up.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class ScopedSettingsApiTests(JarvisFactory factory)
{
    private const string Public = "https://8.8.8.8/v1";

    private readonly Guid _home = Guid.NewGuid();
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _member = Guid.NewGuid();
    private readonly Guid _guest = Guid.NewGuid();

    private HttpClient As(Guid user, params string[] roles) => factory.CreateClient(TestJwt.CreateToken(user, null, roles));

    private string HomeUrl => $"/jarvis/api/v1/households/{_home}/llm-settings";

    private void Seed()
    {
        factory.Roles.Set[(_home, _owner)] = HouseholdRole.Owner;
        factory.Roles.Set[(_home, _member)] = HouseholdRole.Member;
        factory.Roles.Set[(_home, _guest)] = HouseholdRole.Guest;
    }

    [Fact]
    public async Task Roles_decide_who_reads_and_who_changes_a_households_model()
    {
        Seed();
        var provider = new { mode = "ExternalProvider", baseUrl = Public, model = "m", apiKey = "secret", timeoutSeconds = 15 };

        Assert.Equal(HttpStatusCode.NotFound, (await As(Guid.NewGuid()).GetAsync(HomeUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As(_member).PutAsJsonAsync(HomeUrl, provider)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As(_member).PostAsync(HomeUrl + "/test", null)).StatusCode);
        var saved = await As(_owner).PutAsJsonAsync(HomeUrl, provider);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var text = await saved.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
        Assert.Contains("\"apiKeySet\":true", text, StringComparison.Ordinal);

        var seen = JsonDocument.Parse(await As(_member).GetStringAsync(HomeUrl)).RootElement;
        Assert.Equal("Household", seen.GetProperty("effectiveMode").GetString());
        Assert.Equal("m", seen.GetProperty("effectiveModel").GetString());
        Assert.Null(seen.GetProperty("baseUrl").GetString());
    }

    [Fact]
    public async Task A_new_origin_needs_the_key_again_and_an_address_inside_the_network_is_refused()
    {
        Seed();
        await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "ExternalProvider", baseUrl = Public, model = "m", apiKey = "secret" });

        var moved = await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "ExternalProvider", baseUrl = "https://1.1.1.1/v1", model = "m" });
        var inside = await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "ExternalProvider", baseUrl = "https://10.0.0.1/v1", model = "m", apiKey = "k" });
        var plain = await As(_owner).PostAsJsonAsync(HomeUrl + "/test", new { mode = "ExternalProvider", baseUrl = "https://169.254.169.254/v1", model = "m", apiKey = "k" });

        Assert.Equal(HttpStatusCode.BadRequest, moved.StatusCode);
        Assert.Contains("jarvis.llm_key_required", await moved.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("jarvis.llm_ssrf_blocked", await inside.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, plain.StatusCode);
        Assert.Contains("jarvis.llm_ssrf_blocked", await plain.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Picking_a_members_computer_tells_it_with_the_household_name()
    {
        Seed();
        var client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Authorization = $"Bearer {TestJwt.CreateToken(_member)}";
        using var socket = await client.ConnectAsync(new Uri("ws://localhost/jarvis/model-link"), CancellationToken.None);
        var buffer = new byte[4096];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await socket.ReceiveAsync(buffer, timeout.Token);

        await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "MemberDesktop", desktopUserId = _member });

        var received = await socket.ReceiveAsync(buffer, timeout.Token);
        var frame = JsonDocument.Parse(buffer.AsMemory(0, received.Count)).RootElement;
        Assert.Equal("consent_request", frame.GetProperty("type").GetString());
        Assert.Equal(_home.ToString(), frame.GetProperty("householdId").GetString());
        Assert.Equal("Dom Kowalskich", frame.GetProperty("householdName").GetString());
    }

    [Fact]
    public async Task The_save_still_succeeds_and_the_frame_is_nameless_when_the_household_name_cannot_be_read()
    {
        Seed();
        factory.Roles.NameDown = true;
        try
        {
            var client = factory.Server.CreateWebSocketClient();
            client.ConfigureRequest = request => request.Headers.Authorization = $"Bearer {TestJwt.CreateToken(_member)}";
            using var socket = await client.ConnectAsync(new Uri("ws://localhost/jarvis/model-link"), CancellationToken.None);
            var buffer = new byte[4096];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await socket.ReceiveAsync(buffer, timeout.Token);

            var saved = await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "MemberDesktop", desktopUserId = _member });

            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            var received = await socket.ReceiveAsync(buffer, timeout.Token);
            Assert.Equal("", JsonDocument.Parse(buffer.AsMemory(0, received.Count)).RootElement.GetProperty("householdName").GetString());
        }
        finally
        {
            factory.Roles.NameDown = false;
        }
    }

    [Fact]
    public async Task A_members_computer_waits_for_consent_and_the_member_decides_and_withdraws()
    {
        Seed();
        var guest = await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "MemberDesktop", desktopUserId = _guest });
        Assert.Equal(HttpStatusCode.BadRequest, guest.StatusCode);
        Assert.Contains("jarvis.llm_desktop_member_invalid", await guest.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var picked = await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "MemberDesktop", desktopUserId = _member });
        Assert.Equal(HttpStatusCode.OK, picked.StatusCode);
        Assert.Contains("\"consentStatus\":\"Pending\"", await picked.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains(factory.Published, m => m is NotificationRequested n && n.UserIds.Contains(_member) && n.HouseholdId == _home);

        var other = await As(_guest).PostAsJsonAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{_home}", new { approve = true });
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        var list = await As(_member).GetFromJsonAsync<List<JsonElement>>("/jarvis/api/v1/account/llm-settings/desktop-consents");
        Assert.Contains(list!, c => c.GetProperty("householdId").GetGuid() == _home && c.GetProperty("status").GetString() == "Pending");

        var approved = await As(_member).PostAsJsonAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{_home}", new { approve = true });
        Assert.Contains("\"status\":\"Approved\"", await approved.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var effective = JsonDocument.Parse(await As(_member).GetStringAsync(HomeUrl)).RootElement;
        Assert.Equal("HouseholdDesktop", effective.GetProperty("effectiveMode").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await As(_member).DeleteAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{_home}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await As(_member).DeleteAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{_home}")).StatusCode);
        var after = JsonDocument.Parse(await As(_member).GetStringAsync(HomeUrl)).RootElement;
        Assert.Equal("Server", after.GetProperty("effectiveMode").GetString());
    }

    [Fact]
    public async Task Losing_the_role_or_the_account_clears_the_binding_and_forgetting_deletes_the_persons_settings()
    {
        Seed();
        await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "MemberDesktop", desktopUserId = _member });
        await As(_member).PostAsJsonAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{_home}", new { approve = true });
        await As(_member).PutAsJsonAsync("/jarvis/api/v1/account/llm-settings", new { mode = "MyDesktop" });

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IScopedModelCleanup>().ReleaseDesktopAsync(_home, _member, CancellationToken.None);
            var db = scope.ServiceProvider.GetRequiredService<JarvisDbContext>();
            Assert.Equal(LlmMode.ServerDefault, (await db.HouseholdLlmSettings.AsNoTracking().SingleAsync(s => s.HouseholdId == _home)).Mode);
            await scope.ServiceProvider.GetRequiredService<IScopedModelCleanup>().ForgetUserAsync(_member, CancellationToken.None);
            Assert.False(await db.AccountLlmSettings.AnyAsync(s => s.UserId == _member));
        }
    }

    [Fact]
    public async Task The_account_model_has_its_own_settings_and_an_assistants_token_is_refused()
    {
        var person = Guid.NewGuid();

        var saved = await As(person).PutAsJsonAsync("/jarvis/api/v1/account/llm-settings", new { mode = "ExternalProvider", baseUrl = Public, model = "m", apiKey = "k" });
        var text = await saved.Content.ReadAsStringAsync();
        var assistant = factory.CreateClient(TestJwt.CreateDelegatedToken(person));

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.DoesNotContain("\"k\"", text, StringComparison.Ordinal);
        Assert.Contains("\"apiKeySet\":true", text, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await assistant.GetAsync("/jarvis/api/v1/account/llm-settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await assistant.GetAsync(HomeUrl)).StatusCode);
    }

    [Fact]
    public async Task Only_the_server_owner_changes_the_switch_and_with_it_off_nobody_saves_a_model()
    {
        Seed();
        var admin = As(Guid.NewGuid(), "Admin");
        var owner = As(Guid.NewGuid(), "Owner");
        try
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync("/jarvis/api/v1/admin/llm-settings", new { allowScopedModels = false })).StatusCode);
            var off = await owner.PutAsJsonAsync("/jarvis/api/v1/admin/llm-settings", new { allowScopedModels = false });
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
            Assert.Contains("\"allowScopedModels\":false", await off.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/jarvis/api/v1/admin/llm-settings", new { allowScopedModels = false })).StatusCode);

            var home = await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "ServerDefault" });
            var mine = await As(_member).PutAsJsonAsync("/jarvis/api/v1/account/llm-settings", new { mode = "ServerDefault" });
            Assert.Equal(HttpStatusCode.Forbidden, home.StatusCode);
            Assert.Contains("jarvis.scoped_models_disabled", await home.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, mine.StatusCode);
        }
        finally
        {
            // Other tests expect the settings row to be absent: put the database back as it was.
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<JarvisDbContext>().LlmSettings.ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task A_members_computer_is_not_tested_before_the_member_approves()
    {
        Seed();
        await As(_owner).PutAsJsonAsync(HomeUrl, new { mode = "MemberDesktop", desktopUserId = _member });

        var pending = JsonDocument.Parse(await (await As(_owner).PostAsync(HomeUrl + "/test", null)).Content.ReadAsStringAsync()).RootElement;
        var view = JsonDocument.Parse(await As(_owner).GetStringAsync(HomeUrl)).RootElement;
        await As(_member).PostAsJsonAsync($"/jarvis/api/v1/account/llm-settings/desktop-consents/{_home}", new { approve = false });
        var declined = JsonDocument.Parse(await (await As(_owner).PostAsync(HomeUrl + "/test", null)).Content.ReadAsStringAsync()).RootElement;

        Assert.False(pending.GetProperty("ok").GetBoolean());
        Assert.Equal("consent required", pending.GetProperty("error").GetString());
        Assert.False(view.GetProperty("desktopConnected").GetBoolean());
        Assert.False(declined.GetProperty("ok").GetBoolean());
        Assert.Equal("consent required", declined.GetProperty("error").GetString());
    }

    [Fact]
    public async Task A_refused_save_does_not_flip_the_switch()
    {
        var owner = As(Guid.NewGuid(), "Owner");
        const string Admin = "/jarvis/api/v1/admin/llm-settings";

        var bad = await owner.PutAsJsonAsync(Admin, new { allowScopedModels = false, baseUrl = "not a url", model = "m" });
        var now = JsonDocument.Parse(await owner.GetStringAsync(Admin)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.True(now.GetProperty("allowScopedModels").GetBoolean());
    }

    [Fact]
    public async Task Assistants_and_satellites_are_refused_on_every_model_settings_route()
    {
        Seed();
        var routes = new[] { "/jarvis/api/v1/admin/llm-settings", HomeUrl, "/jarvis/api/v1/account/llm-settings" };
        var client = factory.CreateClient(TestJwt.CreateDelegatedToken(_owner));
        var satellite = factory.CreateClient(TestJwt.CreateDeviceToken(Guid.NewGuid(), _home));

        foreach (var route in routes)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(route)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(route, new { mode = "ServerDefault" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(route + "/test", null)).StatusCode);

            Assert.Equal(HttpStatusCode.Forbidden, (await satellite.GetAsync(route)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await satellite.PutAsJsonAsync(route, new { mode = "ServerDefault" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await satellite.PostAsync(route + "/test", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await satellite.GetAsync("/jarvis/api/v1/account/llm-settings/desktop-consents")).StatusCode);
        }
    }

    [Fact]
    public async Task Moving_the_switch_keeps_the_env_address_and_model()
    {
        var owner = As(Guid.NewGuid(), "Owner");
        const string Admin = "/jarvis/api/v1/admin/llm-settings";
        try
        {
            var before = JsonDocument.Parse(await owner.GetStringAsync(Admin)).RootElement;
            await owner.PutAsJsonAsync(Admin, new { allowScopedModels = false });
            var after = JsonDocument.Parse(await owner.GetStringAsync(Admin)).RootElement;

            Assert.Equal(before.GetProperty("baseUrl").GetString(), after.GetProperty("baseUrl").GetString());
            Assert.Equal(before.GetProperty("model").GetString(), after.GetProperty("model").GetString());
            Assert.False(after.GetProperty("allowScopedModels").GetBoolean());
        }
        finally
        {
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<JarvisDbContext>().LlmSettings.ExecuteDeleteAsync();
        }
    }
}

using Jarvis.Infrastructure.Gateway;
using Microsoft.Extensions.Caching.Memory;
using Jarvis.Infrastructure.Persistence;
using Jarvis.Domain.Runs;
using Jarvis.Api.Gateway;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeApps.BuildingBlocks.Testing;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.5–2.12, 2.32 over HTTP: POST /automations/{id}/run, the Member/Guest rules, the schedule and the time zone.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class AutomationRunApiTests(JarvisFactory factory)
{
    private const string Url = "/jarvis/api/v1/automations";

    private readonly Guid _admin = Guid.NewGuid();
    private readonly Guid _member = Guid.NewGuid();
    private readonly Guid _guest = Guid.NewGuid();
    private readonly Guid _stranger = Guid.NewGuid();
    private readonly Guid _home = Guid.NewGuid();

    [Fact]
    public async Task A_member_who_may_run_it_gets_the_result_and_a_guest_or_a_stranger_does_not()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false);

        var member = await Client(_member).PostAsJsonAsync($"{Url}/{id}/run", new { });
        Assert.Equal(HttpStatusCode.OK, member.StatusCode);
        var result = await member.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrEmpty(result.GetProperty("runId").GetString()));
        Assert.Equal("Succeeded", result.GetProperty("status").GetString());

        await Refused(await Client(_guest).PostAsJsonAsync($"{Url}/{id}/run", new { }), HttpStatusCode.Forbidden, "jarvis.forbidden");
        await Refused(await Client(_stranger).PostAsJsonAsync($"{Url}/{id}/run", new { }), HttpStatusCode.NotFound, "jarvis.automation_not_found");
    }

    [Fact]
    public async Task A_dry_run_answers_200_400_403_and_429()
    {
        Household();
        var author = Guid.NewGuid();
        factory.Roles.Set[(_home, author)] = HouseholdRole.Admin;
        object Body(params object[] nodes) => new
        {
            scope = "Household",
            householdId = _home,
            graph = new
            {
                version = 2,
                nodes,
                edges = nodes.Length > 1 ? [new { id = "e1", from = "t", fromPort = "out", to = "a1" }] : Array.Empty<object>(),
            },
        };
        var trigger = new { id = "t", type = "trigger_manual", position = new { x = 0, y = 0 }, config = new { scope = "Household" } };
        var notify = new { id = "a1", type = "notify", position = new { x = 280, y = 0 }, config = new { userIds = new[] { _admin }, title = "t", body = "b" } };

        var tried = await Client(author).PostAsJsonAsync($"{Url}/dry-run", Body(trigger, notify));
        Assert.Equal(HttpStatusCode.OK, tried.StatusCode);
        var result = await tried.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SkippedDryRun", result.GetProperty("steps")[0].GetProperty("status").GetString());

        await Refused(await Client(author).PostAsJsonAsync($"{Url}/dry-run", Body(trigger)), HttpStatusCode.BadRequest, "jarvis.invalid_automation");
        await Refused(await Client(_guest).PostAsJsonAsync($"{Url}/dry-run", Body(trigger, notify)), HttpStatusCode.Forbidden, "jarvis.forbidden");
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Client(author).PostAsJsonAsync($"{Url}/dry-run", Body(trigger, notify))).StatusCode);
        }

        await Refused(await Client(author).PostAsJsonAsync($"{Url}/dry-run", Body(trigger, notify)), (HttpStatusCode)429, "jarvis.rate_limited");
    }

    [Fact]
    public async Task A_schedule_is_not_run_by_hand_even_for_its_admin()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false, schedule: new { scope = "Household", mode = "daily", time = "02:30" });

        await Refused(await Client(_admin).PostAsJsonAsync($"{Url}/{id}/run", new { }), HttpStatusCode.Forbidden, "jarvis.forbidden");
    }

    [Fact]
    public async Task The_sixth_run_in_a_minute_is_too_many_requests()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Client(_admin).PostAsJsonAsync($"{Url}/{id}/run", new { })).StatusCode);
        }

        await Refused(await Client(_admin).PostAsJsonAsync($"{Url}/{id}/run", new { }), (HttpStatusCode)429, "jarvis.rate_limited");
    }

    [Fact]
    public async Task A_connected_app_cannot_run_an_automation_in_a_household_that_is_read_only()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false);
        factory.Ceilings.Set[_home] = new HouseholdCeiling(true, true, true, true, true) { AutomationsCanChange = true };
        try
        {
            await using var mcp = await McpTestClient.ConnectAsync(
                factory.CreateClient(TestJwt.CreateAppToken(_admin, JarvisFactory.Resource, "app_claude")), "jarvis/mcp");

            var (text, isError) = await mcp.CallTextAsync("automations_run", new Dictionary<string, object?> { ["automationId"] = id.ToString() });

            Assert.True(isError);
            Assert.Contains("read-only", text, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, (await Client(_admin).GetAsync($"{Url}?householdId={_home}")).StatusCode);
        }
        finally
        {
            factory.Ceilings.Set[_home] = new HouseholdCeiling(true, false, true, true, true) { AutomationsCanChange = true };
        }
    }

    [Fact]
    public async Task A_connected_app_cannot_run_an_automation_where_jarvis_is_switched_off()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false);
        factory.Ceilings.Set[_home] = new HouseholdCeiling(false, false, true, true, true) { AutomationsCanChange = true };
        await using var mcp = await McpTestClient.ConnectAsync(
            factory.CreateClient(TestJwt.CreateAppToken(_admin, JarvisFactory.Resource, "app_claude")), "jarvis/mcp");

        var (text, isError) = await mcp.CallTextAsync("automations_run", new Dictionary<string, object?> { ["automationId"] = id.ToString() });

        Assert.True(isError);
        Assert.Contains("switched off", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_satellite_run_reaches_neither_another_household_nor_the_account()
    {
        Household();
        var here = await Create(allowMembers: true, allowGuests: false);
        var other = Guid.NewGuid();
        factory.Roles.Set[(other, _admin)] = HouseholdRole.Admin;
        var elsewhere = await Create(allowMembers: true, allowGuests: false, householdId: other);
        var own = await Create(allowMembers: true, allowGuests: false, account: true);
        var run = AssistantRun.Start(_admin, "voice", null, _home, "q", TimeProvider.System, satellite: true);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JarvisDbContext>();
            db.Add(run);
            await db.SaveChangesAsync();
        }

        var http = factory.CreateClient(TestJwt.CreateDelegatedToken(_admin));
        http.DefaultRequestHeaders.Add(RunHeader.Name, run.Id.ToString());
        await using var mcp = await McpTestClient.ConnectAsync(http, "jarvis/mcp");
        Task<(string Text, bool IsError)> Call(Guid id) =>
            mcp.CallTextAsync("automations_run", new Dictionary<string, object?> { ["automationId"] = id.ToString() });

        Assert.True((await Call(elsewhere)).IsError);
        Assert.True((await Call(own)).IsError);
        Assert.False((await Call(here)).IsError);
    }

    [Fact]
    public async Task Only_admins_run_it_when_the_admin_switched_members_off()
    {
        Household();
        var id = await Create(allowMembers: false, allowGuests: false);

        await Refused(await Client(_member).PostAsJsonAsync($"{Url}/{id}/run", new { }), HttpStatusCode.Forbidden, "jarvis.forbidden");
        Assert.Equal(HttpStatusCode.OK, (await Client(_admin).PostAsJsonAsync($"{Url}/{id}/run", new { })).StatusCode);
    }

    [Fact]
    public async Task A_guest_runs_it_only_when_it_is_marked_for_guests()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: true);

        Assert.Equal(HttpStatusCode.OK, (await Client(_guest).PostAsJsonAsync($"{Url}/{id}/run", new { })).StatusCode);
    }

    [Fact]
    public async Task An_unknown_automation_is_not_found()
    {
        Household();

        await Refused(await Client(_admin).PostAsJsonAsync($"{Url}/{Guid.NewGuid()}/run", new { }), HttpStatusCode.NotFound, "jarvis.automation_not_found");
    }

    [Fact]
    public async Task A_missing_required_parameter_is_refused_and_given_one_runs()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false, inputs: [new { name = "room", type = "text" }]);

        await Refused(await Client(_member).PostAsJsonAsync($"{Url}/{id}/run", new { }), HttpStatusCode.BadRequest, "jarvis.invalid_inputs");
        Assert.Equal(HttpStatusCode.OK, (await Client(_member).PostAsJsonAsync($"{Url}/{id}/run", new { inputs = new { room = "kuchnia" } })).StatusCode);
    }

    [Fact]
    public async Task A_switched_off_automation_is_refused_with_a_conflict()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false);
        Assert.Equal(HttpStatusCode.OK, (await Client(_admin).PatchAsJsonAsync($"{Url}/{id}/enabled", new { enabled = false })).StatusCode);

        await Refused(await Client(_member).PostAsJsonAsync($"{Url}/{id}/run", new { }), HttpStatusCode.Conflict, "jarvis.automation_disabled");
    }

    [Fact]
    public async Task A_daily_time_moves_to_the_new_household_zone_when_the_zone_changes()
    {
        Household();
        var id = await Create(allowMembers: true, allowGuests: false, schedule: new { scope = "Household", mode = "daily", time = "02:30" });
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var cache = factory.Services.GetRequiredService<IMemoryCache>();
        var cached = ("HouseholdsCeilings", _home);
        cache.Set(cached, "old settings");

        await factory.Services.GetRequiredService<IBus>().Publish(new HouseholdTimeZoneChanged(_home, "America/New_York"));

        // The consumer works in the background: wait until the next slot is 02:30 in the new zone.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        DateTimeOffset? next = null;
        while (next is not { } at || TimeZoneInfo.ConvertTime(at, newYork).TimeOfDay != TimeSpan.FromHours(2.5))
        {
            await Task.Delay(100, timeout.Token);
            next = await NextRunAt(id);
        }

        Assert.Equal(TimeSpan.FromHours(2.5), TimeZoneInfo.ConvertTime(next!.Value, newYork).TimeOfDay);
        Assert.False(cache.TryGetValue(cached, out _));
    }

    private void Household()
    {
        factory.Roles.Set[(_home, _admin)] = HouseholdRole.Admin;
        factory.Roles.Set[(_home, _member)] = HouseholdRole.Member;
        factory.Roles.Set[(_home, _guest)] = HouseholdRole.Guest;
        factory.Ceilings.Set[_home] = new HouseholdCeiling(true, false, true, true, true) { AutomationsCanChange = true };
    }

    private async Task<Guid> Create(bool allowMembers, bool allowGuests, object[]? inputs = null, object? schedule = null, Guid? householdId = null, bool account = false)
    {
        var triggerType = schedule is null ? "trigger_manual" : "trigger_schedule";
        var scopeName = account ? "Account" : "Household";
        object triggerConfig = schedule ?? new { scope = scopeName, inputs = inputs ?? [] };
        var body = new
        {
            scope = scopeName,
            householdId = account ? (Guid?)null : householdId ?? _home,
            name = "Wieczór",
            allowMembersToRun = allowMembers,
            allowGuests,
            confirmActions = false,
            graph = new
            {
                version = 2,
                nodes = new object[]
                {
                    new { id = "t", type = triggerType, position = new { x = 80, y = 80 }, config = triggerConfig },
                    new { id = "a1", type = "notify", position = new { x = 640, y = 80 }, config = new { userIds = new[] { _admin }, title = "t", body = "b" } },
                },
                edges = new[] { new { id = "e1", from = "t", fromPort = "out", to = "a1" } },
            },
        };
        var created = await Client(_admin).PostAsJsonAsync(Url, body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<DateTimeOffset?> NextRunAt(Guid id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IAutomationRepository>().FindAsync(id, CancellationToken.None))?.NextRunAt;
    }

    private HttpClient Client(Guid user) => factory.CreateClient(TestJwt.CreateTokenWithClient(user, "web"));

    private static async Task Refused(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}

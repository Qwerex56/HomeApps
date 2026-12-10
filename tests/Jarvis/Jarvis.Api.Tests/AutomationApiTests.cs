using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeApps.BuildingBlocks.Testing;
using HomeApps.Contracts.Devices;
using HomeApps.Contracts.Events;
using HomeApps.Contracts.HomeMix;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Accounts.ForgetUser;
using Jarvis.Application.Automations.RememberTimeZone;
using Jarvis.Application.Gateway;
using Jarvis.Application.Housekeeping.ApplyRetention;
using Jarvis.Domain.Automations;
using Jarvis.Infrastructure.Persistence;
using MassTransit;
using MassTransit.Testing;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>household-events S5 over HTTP and against Postgres: rights, errors, a run end to end, cleanup.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class AutomationApiTests(JarvisFactory factory)
{
    private const string Url = "/jarvis/api/v1/automations";

    private readonly Guid _admin = Guid.NewGuid();
    private readonly Guid _member = Guid.NewGuid();
    private readonly Guid _home = Guid.NewGuid();

    [Fact]
    public async Task Only_the_apps_own_token_of_a_member_or_higher_gets_in()
    {
        Household();
        var guest = Guid.NewGuid();
        factory.Roles.Set[(_home, guest)] = HouseholdRole.Guest;
        var app = factory.CreateClient(TestJwt.CreateAppToken(_admin, JarvisFactory.Resource, "app_claude"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"{Url}?householdId={_home}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync($"{Url}?householdId={_home}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync("/jarvis/api/v1/actions")).StatusCode);
        Assert.Equal("[]", await (await Client(guest).GetAsync($"{Url}?householdId={_home}")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Client(Guid.NewGuid()).GetAsync($"{Url}?householdId={_home}")).StatusCode);
    }

    [Fact]
    public async Task Only_an_admin_decides_on_a_waiting_automation_and_only_once()
    {
        Household();
        var id = (await (await Client(_member).PostAsJsonAsync(Url, Body(Notify(_admin), false))).Content.ReadFromJsonAsync<Row>())!.Id;
        var body = new { approve = true };

        await Refused(await Client(_member).PostAsJsonAsync($"{Url}/{id}/decide", body), HttpStatusCode.Forbidden, "jarvis.forbidden");
        Assert.Equal(HttpStatusCode.OK, (await Client(_admin).PostAsJsonAsync($"{Url}/{id}/decide", body)).StatusCode);
        await Refused(await Client(_admin).PostAsJsonAsync($"{Url}/{id}/decide", body), HttpStatusCode.Conflict, "jarvis.not_pending_approval");
    }

    [Fact]
    public async Task A_guest_cannot_create_an_automation()
    {
        Household();
        var guest = Guid.NewGuid();
        factory.Roles.Set[(_home, guest)] = HouseholdRole.Guest;

        await Refused(await Client(guest).PostAsJsonAsync(Url, Body(Notify(guest), false)), HttpStatusCode.Forbidden, "jarvis.forbidden");
    }

    [Fact]
    public async Task A_cards_decision_counts_only_from_an_admin_on_the_current_request()
    {
        Household();
        var id = (await (await Client(_member).PostAsJsonAsync(Url, Body(Notify(_admin), false))).Content.ReadFromJsonAsync<Row>())!.Id;
        var requested = factory.Published.OfType<AutomationApprovalRequested>().Single(r => r.AutomationId == id).RequestedAt;

        await Submit(id, _member, requested);
        await Submit(id, _admin, requested.AddSeconds(-1));
        Assert.Empty(Decisions(id));
        Assert.False((await Rows($"{Url}?householdId={_home}", _admin)).Single().Enabled);

        await Submit(id, _admin, requested);
        await Eventually(() => Task.FromResult(Decisions(id).Count == 1));
        Assert.True(Decisions(id)[0].Approved);
        Assert.True((await Rows($"{Url}?householdId={_home}", _admin)).Single().Enabled);

        // Decided already: the card is told how it ended.
        await Submit(id, _admin, requested, approve: false);
        await Eventually(() => Task.FromResult(Decisions(id).Count == 2));
        Assert.True(Decisions(id)[1].Approved);

        (await Client(_admin).DeleteAsync($"{Url}/{id}")).EnsureSuccessStatusCode();
        await Submit(id, _admin, requested);
        await Eventually(() => Task.FromResult(Decisions(id).Count == 3));
        Assert.False(Decisions(id)[2].Approved);
    }

    private List<AutomationApprovalDecided> Decisions(Guid id) =>
        [.. factory.Published.OfType<AutomationApprovalDecided>().Where(d => d.AutomationId == id)];

    private async Task Submit(Guid id, Guid by, DateTimeOffset requested, bool approve = true)
    {
        int Consumed() => factory.Harness.Consumed.Select<AutomationApprovalSubmitted>().Count(c => c.Context.Message.AutomationId == id);
        var before = Consumed();
        await Publish(new AutomationApprovalSubmitted(id, _home, by, approve, null, requested));
        await Eventually(() => Task.FromResult(Consumed() > before));
        Assert.Null(factory.Harness.Consumed.Select<AutomationApprovalSubmitted>().Last(c => c.Context.Message.AutomationId == id).Exception);
    }

    [Fact]
    public async Task Saving_answers_with_the_contracts_codes_and_a_waiting_automation_cannot_be_switched_on()
    {
        Household();

        await Refused(await Client(_admin).PostAsJsonAsync(Url, Body(Webhook("https://example.com/h"), false)), HttpStatusCode.Conflict, "jarvis.confirmation_required");
        await Refused(await Client(_admin).PostAsJsonAsync(Url, Body(Webhook("https://169.254.169.254/h"), true)), HttpStatusCode.BadRequest, "jarvis.invalid_webhook_url");

        var created = await Client(_member).PostAsJsonAsync(Url, Body(Notify(_admin), false));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<Row>())!.Id;
        await Refused(await Client(_member).PatchAsJsonAsync($"{Url}/{id}/enabled", new { enabled = true }), HttpStatusCode.Conflict, "jarvis.awaiting_approval");
        Assert.Equal(HttpStatusCode.NotFound, (await Client(Guid.NewGuid()).DeleteAsync($"{Url}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client(_admin).GetAsync($"{Url}/{id}/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Client(_admin).DeleteAsync($"{Url}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client(_admin).GetAsync($"{Url}/{id}/runs")).StatusCode);
    }

    [Fact]
    public async Task A_device_change_runs_the_tool_logs_it_for_admins_only_and_shows_the_last_run()
    {
        Household();
        factory.DevicesSource.Reset();
        factory.DevicesSource.Tools = [FakeToolSet.Household("therm_set", _home, destructive: true)];
        try
        {
            var action = new { kind = "mcp_tool", tool = "device_therm_set", args = new { control = "mode" } };
            var created = await Client(_admin).PostAsJsonAsync(Url, Body(action, true));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var id = (await created.Content.ReadFromJsonAsync<Row>())!.Id;

            await Publish(new DeviceStateChanged(_home, Guid.NewGuid(), "station", """{"temperature":13}""", DateTimeOffset.UtcNow));
            await Eventually(async () => (await Rows($"{Url}?householdId={_home}", _admin)).Single().LastRunStatus == "Succeeded");

            Assert.Contains("therm_set", factory.DevicesSource.Calls);
            Assert.Equal(id, Assert.Single(await Rows($"/jarvis/api/v1/actions?householdId={_home}", _admin)).AutomationId);
            Assert.Empty(await Rows($"/jarvis/api/v1/actions?householdId={_home}", _member));
        }
        finally
        {
            factory.DevicesSource.Reset();
        }
    }

    [Fact]
    public async Task A_removed_device_or_add_on_switches_automations_off()
    {
        Household();
        var device = Guid.NewGuid();
        await Client(_admin).PostAsJsonAsync(Url, Body(Notify(_admin), false, deviceId: device));
        await Client(_admin).PostAsJsonAsync(Url, Body(Notify(_admin), false, source: "notes"));

        await Publish(new DeviceRemoved(_home, device, "Station", DateTimeOffset.UtcNow));
        await Publish(new AddonInstallationRemoved(Guid.NewGuid(), "notes", "Household", _home, DateTimeOffset.UtcNow));

        await Eventually(async () => (await Rows($"{Url}?householdId={_home}", _admin)).All(a => !a.Enabled));
    }

    [Fact]
    public async Task Retention_and_forget_me_clean_the_database()
    {
        Household();
        var own = new { scope = "Account", name = "mine", graph = Graph(new { scope = "Account", source = "accounts", eventType = "account.profile_updated" }, Notify(_admin)) };
        var created = await Client(_admin).PostAsJsonAsync(Url, own);
        var id = (await created.Content.ReadFromJsonAsync<Row>())!.Id;
        var old = DateTimeOffset.UtcNow.AddDays(-400);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JarvisDbContext>();
        db.AutomationRuns.Add(AutomationRun.Record(id, Guid.NewGuid(), AutomationRunStatus.Succeeded, null, null, old, old));
        db.AutomationRuns.Add(AutomationRun.Record(id, Guid.NewGuid(), AutomationRunStatus.Failed, null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        await sender.Send(new RememberTimeZoneCommand(_admin, "Asia/Tokyo"));
        var repository = scope.ServiceProvider.GetRequiredService<IAutomationRepository>();
        Assert.Equal(AutomationRunStatus.Failed, Assert.Single(await repository.ListLastRunsAsync([id], CancellationToken.None)).Status);

        Assert.True((await sender.Send(new ApplyRetentionCommand())).IsSuccess);
        // Old but within the newest 50: kept (2.36).
        Assert.Equal(2, await db.AutomationRuns.CountAsync(r => r.AutomationId == id));

        Assert.True((await sender.Send(new ForgetUserCommand(_admin))).IsSuccess);
        Assert.False(await db.Automations.AnyAsync(a => a.Id == id));
        Assert.False(await db.AutomationRuns.AnyAsync(r => r.AutomationId == id));
        Assert.False(await db.AccountTimeZones.AnyAsync(z => z.UserId == _admin));
    }

    [Fact]
    public async Task Runs_go_only_when_older_than_a_week_and_beyond_the_newest_fifty()
    {
        Household();
        var own = new { scope = "Account", name = "mine", graph = Graph(new { scope = "Account", source = "accounts", eventType = "account.profile_updated" }, Notify(_admin)) };
        var id = (await (await Client(_admin).PostAsJsonAsync(Url, own)).Content.ReadFromJsonAsync<Row>())!.Id;
        var now = DateTimeOffset.UtcNow;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JarvisDbContext>();
        for (var i = 0; i < 55; i++)
        {
            var at = now.AddDays(-10).AddMinutes(i);
            db.AutomationRuns.Add(AutomationRun.Record(id, Guid.NewGuid(), AutomationRunStatus.Succeeded, null, null, at, at));
        }

        db.AutomationRuns.Add(AutomationRun.Record(id, Guid.NewGuid(), AutomationRunStatus.Failed, null, null, now, now));
        await db.SaveChangesAsync();

        Assert.True((await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ApplyRetentionCommand())).IsSuccess);

        Assert.Equal(50, await db.AutomationRuns.CountAsync(r => r.AutomationId == id));
        Assert.Equal(AutomationRunStatus.Failed, Assert.Single(await db.AutomationRuns.Where(r => r.AutomationId == id && r.StartedAt > now.AddDays(-1)).ToListAsync()).Status);
    }

    [Fact]
    public async Task A_bad_block_is_named_in_the_errors_and_a_stale_save_conflicts()
    {
        Household();
        var created = await (await Client(_admin).PostAsJsonAsync(Url, Body(Notify(_admin), false))).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetGuid();
        var bad = new { kind = "notify", notify = new { userIds = new[] { _admin }, title = "", body = "b" } };

        var refused = await Client(_admin).PutAsJsonAsync($"{Url}/{id}", Body(bad, false));

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("jarvis.invalid_automation", problem.GetProperty("code").GetString());
        Assert.Equal("a1", problem.GetProperty("errors")[0].GetProperty("nodeId").GetString());

        var stale = DateTimeOffset.Parse(created.GetProperty("updatedAt").GetString()!, System.Globalization.CultureInfo.InvariantCulture).AddMinutes(-5);
        var body = JsonSerializer.SerializeToElement(Body(Notify(_admin), false));
        var withStamp = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(body.GetRawText())!;
        withStamp["expectedUpdatedAt"] = JsonSerializer.SerializeToElement(stale);
        await Refused(await Client(_admin).PutAsJsonAsync($"{Url}/{id}", withStamp), HttpStatusCode.Conflict, "concurrency.conflict");
    }

    private void Household()
    {
        factory.Roles.Set[(_home, _admin)] = HouseholdRole.Admin;
        factory.Roles.Set[(_home, _member)] = HouseholdRole.Member;
        factory.Ceilings.Set[_home] = new HouseholdCeiling(true, false, true, true, true) { AutomationsCanChange = true };
    }

    private HttpClient Client(Guid user) => factory.CreateClient(TestJwt.CreateTokenWithClient(user, "web"));

    private object Body(object action, bool confirm, Guid? deviceId = null, string source = "devices") => new
    {
        scope = "Household",
        householdId = _home,
        name = "a",
        graph = Graph(new { scope = "Household", source, eventType = "device.state", deviceId }, action),
        confirmActions = confirm,
    };

    /// <summary>A trigger with one action below it, the shape of the graph the editor saves.</summary>
    private static object Graph(object trigger, object action)
    {
        var element = JsonSerializer.SerializeToElement(action);
        var kind = element.GetProperty("kind").GetString();
        object config = kind switch { "notify" => element.GetProperty("notify"), "webhook" => element.GetProperty("webhook"), _ => element };
        return new
        {
            version = 2,
            nodes = new object[]
            {
                new { id = "t", type = "trigger_event", position = new { x = 80, y = 80 }, config = trigger },
                new { id = "a1", type = kind, position = new { x = 640, y = 80 }, config },
            },
            edges = new[] { new { id = "e1", from = "t", fromPort = "out", to = "a1" } },
        };
    }

    private static object Notify(Guid user) => new { kind = "notify", notify = new { userIds = new[] { user }, title = "t", body = "b" } };

    private static object Webhook(string url) => new { kind = "webhook", webhook = new { url } };

    private async Task<List<Row>> Rows(string url, Guid user) => (await Client(user).GetFromJsonAsync<List<Row>>(url))!;

    private Task Publish<T>(T message)
        where T : class => factory.Services.GetRequiredService<IBus>().Publish(message);

    private static async Task Refused(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(code, problem.GetRawText(), StringComparison.Ordinal);
    }

    private static async Task Eventually(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!await condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }

    private sealed record Row(Guid Id, bool Enabled, string? LastRunStatus, Guid? AutomationId);
}

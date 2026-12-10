using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeApps.BuildingBlocks.Testing;
using HomeApps.Contracts.Households;
using Jarvis.Application.Gateway;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.39–2.42 over HTTP and Postgres: a scene saved, run, and its runs linked both ways.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class AutomationSceneApiTests(JarvisFactory factory)
{
    private const string Url = "/jarvis/api/v1/automations";

    private readonly Guid _admin = Guid.NewGuid();
    private readonly Guid _home = Guid.NewGuid();

    [Fact]
    public async Task A_scene_calls_an_automation_and_both_runs_point_at_each_other()
    {
        Household();
        var child = await Save("Heating", "Automation", Graph(("t", "trigger_manual", """{"scope":"Household"}"""), ("n", "notify", $$"""{"userIds":["{{_admin}}"],"title":"t","body":"b"}""")));
        var scene = await Save("Evening", "Scene", Graph(("t", "trigger_manual", """{"scope":"Household"}"""), ("c", "automation_call", $$"""{"automationId":"{{child}}"}""")));

        var run = await Client(_admin).PostAsJsonAsync($"{Url}/{scene}/run", new { });
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);
        var result = await run.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Succeeded", result.GetProperty("status").GetString());
        var runId = result.GetProperty("runId").GetGuid();
        var childRunId = result.GetProperty("steps").EnumerateArray()
            .Single(s => s.GetProperty("nodeId").GetString() == "c").GetProperty("childRunId").GetGuid();

        var childRuns = await Runs(child);
        var called = Assert.Single(childRuns, r => r.GetProperty("id").GetGuid() == childRunId);
        Assert.Equal(runId, called.GetProperty("parentRunId").GetGuid());
        Assert.Equal("scene", called.GetProperty("triggeredVia").GetString());
        Assert.Equal(scene, called.GetProperty("parentAutomationId").GetGuid());

        var sceneRuns = await Runs(scene);
        Assert.Contains(sceneRuns, r => r.GetProperty("id").GetGuid() == runId);
    }

    [Fact]
    public async Task A_scene_inside_a_scene_is_refused_on_save()
    {
        Household();
        var child = await Save("Heating", "Automation", Graph(("t", "trigger_manual", """{"scope":"Household"}"""), ("n", "notify", $$"""{"userIds":["{{_admin}}"],"title":"t","body":"b"}""")));
        var inner = await Save("Inner", "Scene", Graph(("t", "trigger_manual", """{"scope":"Household"}"""), ("c", "automation_call", $$"""{"automationId":"{{child}}"}""")));
        var response = await Client(_admin).PostAsJsonAsync(Url, Body("Outer", "Scene", Graph(
            ("t", "trigger_manual", """{"scope":"Household"}"""), ("c", "automation_call", $$"""{"automationId":"{{inner}}"}"""))));

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, response.StatusCode.ToString());
    }

    private void Household()
    {
        factory.Roles.Set[(_home, _admin)] = HouseholdRole.Admin;
        factory.Ceilings.Set[_home] = new HouseholdCeiling(true, false, true, true, true) { AutomationsCanChange = true };
    }

    private async Task<Guid> Save(string name, string kind, object graph)
    {
        var created = await Client(_admin).PostAsJsonAsync(Url, Body(name, kind, graph));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private object Body(string name, string kind, object graph) => new
    {
        scope = "Household",
        householdId = _home,
        name,
        kind,
        allowMembersToRun = true,
        allowGuests = false,
        confirmActions = false,
        graph,
    };

    private static object Graph(params (string Id, string Type, string Config)[] nodes) => new
    {
        version = 2,
        nodes = nodes.Select((n, i) => new { id = n.Id, type = n.Type, position = new { x = 80 + i * 200, y = 80 }, config = JsonElement.Parse(n.Config) }).ToArray(),
        edges = nodes.Skip(1).Select((n, i) => new { id = $"e{i}", from = nodes[i].Id, fromPort = "out", to = n.Id }).ToArray(),
    };

    private async Task<List<JsonElement>> Runs(Guid id)
    {
        var response = await Client(_admin).GetAsync($"{Url}/{id}/runs");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<JsonElement>>())!;
    }

    private HttpClient Client(Guid user) => factory.CreateClient(TestJwt.CreateTokenWithClient(user, "web"));
}

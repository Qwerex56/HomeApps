using System.Net;
using System.Net.Http.Json;
using HomeApps.BuildingBlocks.Testing;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Automations;
using Jarvis.Domain.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>automations 2.27, 2.31 over HTTP: POST /automations/catalog/sample refuses a changing tool (400), keeps only the shape of a reading tool's answer, and needs the editor's own place in the household.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class CatalogSampleApiTests(JarvisFactory factory) : IAsyncLifetime
{
    private const string Url = "/jarvis/api/v1/automations/catalog/sample";

    private readonly Guid _home = Guid.NewGuid();
    private readonly Guid _member = Guid.NewGuid();
    private readonly Guid _guest = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        factory.ExtraSource.Reset();
        factory.Roles.Set[(_home, _member)] = HouseholdRole.Member;
        factory.Roles.Set[(_home, _guest)] = HouseholdRole.Guest;
        factory.Ceilings.Set[_home] = new HouseholdCeiling(true, false, true, true, true) { AutomationsCanChange = true };
    }

    public async Task DisposeAsync() => factory.ExtraSource.Reset();

    [Fact]
    public async Task A_reading_tool_is_sampled_and_only_its_shape_is_persisted()
    {
        factory.ExtraSource.Tools = [FakeToolSet.Plain("sensor_read", readOnly: true)];

        var response = await Client(_member).PostAsJsonAsync(Url, new { householdId = _home, tool = "extra_sensor_read" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("sensor_read", body, StringComparison.Ordinal);
        Assert.DoesNotContain("done", body, StringComparison.Ordinal);
        Assert.Equal(["sensor_read"], factory.ExtraSource.Calls.ToArray());

        var sample = await Stored("extra_sensor_read");
        Assert.NotNull(sample);
        Assert.DoesNotContain("done", sample!.OutputSchemaJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changing_tool_is_refused_with_400_and_never_called()
    {
        factory.ExtraSource.Tools = [FakeToolSet.Plain("sensor_set", readOnly: false)];

        var response = await Client(_member).PostAsJsonAsync(Url, new { householdId = _home, tool = "extra_sensor_set" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("jarvis.sample_mutating_forbidden", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(factory.ExtraSource.Calls);
        Assert.Null(await Stored("extra_sensor_set"));
    }

    [Fact]
    public async Task An_unknown_tool_is_404_and_never_called()
    {
        var response = await Client(_member).PostAsJsonAsync(Url, new { householdId = _home, tool = "nothing_here" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("jarvis.tool_not_found", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(factory.ExtraSource.Calls);
    }

    [Fact]
    public async Task A_guest_is_refused_and_no_tool_is_called()
    {
        factory.ExtraSource.Tools = [FakeToolSet.Plain("sensor_read", readOnly: true)];

        var response = await Client(_guest).PostAsJsonAsync(Url, new { householdId = _home, tool = "extra_sensor_read" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(factory.ExtraSource.Calls);
        Assert.Null(await Stored("extra_sensor_read"));
    }

    [Fact]
    public async Task Concurrent_and_repeated_samples_of_one_tool_all_succeed()
    {
        factory.ExtraSource.Tools = [FakeToolSet.Plain("sensor_read", readOnly: true)];
        var client = Client(_member);
        var body = new { householdId = _home, tool = "extra_sensor_read" };

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostAsJsonAsync(Url, body)));
        var again = await client.PostAsJsonAsync(Url, body);

        Assert.All(responses.Append(again), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.NotNull(await Stored("extra_sensor_read"));
    }

    [Fact]
    public async Task An_outsider_learns_nothing_about_the_household()
    {
        factory.ExtraSource.Tools = [FakeToolSet.Plain("sensor_read", readOnly: true)];

        var response = await Client(Guid.NewGuid()).PostAsJsonAsync(Url, new { householdId = _home, tool = "extra_sensor_read" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("households.not_found", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Empty(factory.ExtraSource.Calls);
    }

    [Fact]
    public async Task A_source_the_household_does_not_allow_is_forbidden()
    {
        factory.Ceilings.Set[_home] = new HouseholdCeiling(false, false, false, false, false);

        var response = await Client(_member).PostAsJsonAsync(Url, new { householdId = _home, tool = "todo_my_tasks" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("jarvis.forbidden", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Null(await Stored("todo_my_tasks"));
    }

    [Fact]
    public async Task Arguments_that_are_not_an_object_are_a_validation_error()
    {
        factory.ExtraSource.Tools = [FakeToolSet.Plain("sensor_read", readOnly: true)];

        var response = await Client(_member).PostAsJsonAsync(Url, new { householdId = _home, tool = "extra_sensor_read", args = "not an object" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(factory.ExtraSource.Calls);
    }

    private HttpClient Client(Guid user) => factory.CreateClient(TestJwt.CreateTokenWithClient(user, "web"));

    private async Task<CatalogSample?> Stored(string tool)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ICatalogSampleRepository>().FindAsync(EventScope.Household, _home, tool, CancellationToken.None);
    }
}

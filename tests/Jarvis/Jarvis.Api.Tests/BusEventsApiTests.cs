using System.Net;
using System.Net.Http.Json;
using HomeApps.BuildingBlocks.Testing;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Domain.Events;
using MassTransit;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>household-events S2 over HTTP: the history, the live stream's catch-up and its end when a member leaves.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class BusEventsApiTests(JarvisFactory factory)
{
    private readonly Guid _person = Guid.NewGuid();
    private readonly Guid _home = Guid.NewGuid();

    [Fact]
    public async Task A_connected_app_is_refused_and_a_foreign_household_is_not_found()
    {
        var app = factory.CreateClient(TestJwt.CreateAppToken(_person, JarvisFactory.Resource, "app_claude"));
        var person = factory.CreateClient(TestJwt.CreateTokenWithClient(_person, "web"));

        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync("/jarvis/api/v1/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync("/jarvis/api/v1/events/stream")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await person.GetAsync($"/jarvis/api/v1/events?householdId={_home}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await person.GetAsync("/jarvis/api/v1/events?limit=x")).StatusCode);
    }

    [Fact]
    public async Task A_disabled_account_reads_neither_history_nor_stream()
    {
        var client = factory.CreateClient(TestJwt.CreateTokenWithClient(_person, "web"));
        factory.Services.GetRequiredService<IEventStreamRegistry>().Block(_person);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/jarvis/api/v1/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/jarvis/api/v1/events/stream")).StatusCode);
    }

    [Fact]
    public async Task A_reconnect_replays_missed_events_and_leaving_ends_the_stream()
    {
        factory.Roles.Set[(_home, _person)] = HouseholdRole.Member;
        await RecordAsync("test.first");
        var client = factory.CreateClient(TestJwt.CreateToken(_person));
        var first = Assert.Single((await client.GetFromJsonAsync<List<Row>>($"/jarvis/api/v1/events?householdId={_home}"))!);
        await RecordAsync("test.second");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/jarvis/api/v1/events/stream");
        request.Headers.Add("Last-Event-ID", first.Id.ToString());
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));
        var line = string.Empty;
        while (line is not null && !line.Contains("test.second", StringComparison.Ordinal))
        {
            line = await reader.ReadLineAsync(timeout.Token);
        }

        Assert.NotNull(line);
        factory.Roles.Set.TryRemove((_home, _person), out _);
        await factory.Services.GetRequiredService<IBus>().Publish(new MemberLeft(_home, _person, MemberLeftReason.Removed), timeout.Token);
        while (await reader.ReadLineAsync(timeout.Token) is not null)
        {
        }
    }

    private async Task RecordAsync(string type)
    {
        using var scope = factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RecordBusEventCommand(
            EventScope.Household, _home, null, "devices", type, "s", EventVisibility.Member, DateTimeOffset.UtcNow));
        Assert.True(result.IsSuccess);
    }

    private sealed record Row(Guid Id, string Type);
}

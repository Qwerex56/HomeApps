using System.Security.Claims;
using HomeApps.BuildingBlocks.Testing;
using Jarvis.Application.Events.RecordBusEvent;
using Jarvis.Domain.Events;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>The gateway's <c>jarvis_events</c>: the person's own events, and a connected app's only with "Read events".</summary>
[Collection(nameof(JarvisCollection))]
public sealed class EventsToolGatewayTests(JarvisFactory factory)
{
    private const string Endpoint = "jarvis/mcp";
    private readonly Guid _person = Guid.NewGuid();

    [Fact]
    public async Task The_person_reads_their_own_account_events()
    {
        await RecordAsync("account.signed_in");
        await using var mcp = await McpTestClient.ConnectAsync(factory.CreateClient(TestJwt.CreateToken(_person)), Endpoint);

        Assert.Contains("jarvis_events", (await mcp.ListToolsAsync()).Select(t => t.Name));
        var (text, isError) = await mcp.CallTextAsync("jarvis_events", new Dictionary<string, object?> { ["scope"] = "account" });

        Assert.False(isError);
        Assert.Contains("accounts account.signed_in account: Zalogowano", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connected_app_needs_the_read_consent()
    {
        await RecordAsync("account.signed_in");
        await using var bare = await McpTestClient.ConnectAsync(factory.CreateClient(App()), Endpoint);
        await using var reader = await McpTestClient.ConnectAsync(factory.CreateClient(App(new Claim("ev_read", "true"), new Claim("ev_acc", "true"))), Endpoint);
        await using var householdsOnly = await McpTestClient.ConnectAsync(factory.CreateClient(App(new Claim("ev_read", "true"))), Endpoint);

        Assert.True((await bare.CallTextAsync("jarvis_events", new Dictionary<string, object?>())).IsError);
        Assert.Contains("account.signed_in", (await reader.CallTextAsync("jarvis_events", new Dictionary<string, object?>())).Text, StringComparison.Ordinal);
        Assert.DoesNotContain("account.signed_in", (await householdsOnly.CallTextAsync("jarvis_events", new Dictionary<string, object?>())).Text, StringComparison.Ordinal);
    }

    private async Task RecordAsync(string type)
    {
        using var scope = factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RecordBusEventCommand(
            EventScope.Account, null, _person, "accounts", type, "Zalogowano się na konto", EventVisibility.OwnerOnly, DateTimeOffset.UtcNow));
        Assert.True(result.IsSuccess);
    }

    private string App(params Claim[] claims) =>
        TestJwt.CreateAppToken(_person, JarvisFactory.Resource, "app_agent", [new Claim("sid", Guid.NewGuid().ToString()), .. claims]);
}

using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using HomeApps.BuildingBlocks.Testing;
using Jarvis.Application.Abstractions;
using Jarvis.Infrastructure.ModelLink;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>jarvis-model-per-scope 4.2 and 4.3: a person's computer lends its model over <c>/jarvis/model-link</c>.</summary>
[Collection(nameof(JarvisCollection))]
public sealed class ModelLinkTests(JarvisFactory factory)
{
    private readonly Guid _person = Guid.NewGuid();

    private Task<WebSocket> ConnectAsync(string token)
    {
        var client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Authorization = $"Bearer {token}";
        return client.ConnectAsync(new Uri("ws://localhost/jarvis/model-link"), CancellationToken.None);
    }

    private static Task SendAsync(WebSocket socket, object message) =>
        socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, CancellationToken.None);

    private static async Task<JsonElement> ReceiveAsync(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var buffer = new byte[64 * 1024];
        var received = await socket.ReceiveAsync(buffer, timeout.Token);
        return JsonSerializer.Deserialize<JsonElement>(buffer.AsSpan(0, received.Count));
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task A_persons_token_connects_and_the_hello_names_the_model()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        Assert.Equal("ready", (await ReceiveAsync(socket)).GetProperty("type").GetString());

        await SendAsync(socket, new { type = "hello", model = "llama3.2" });

        var presence = factory.Services.GetRequiredService<IDesktopPresence>();
        await WaitAsync(() => presence.ModelName(_person) is not null);
        Assert.True(presence.IsConnected(_person));
        Assert.Equal("llama3.2", presence.ModelName(_person));
    }

    [Fact]
    public async Task A_satellite_token_is_refused()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync(TestJwt.CreateDeviceToken(_person, Guid.NewGuid())));
    }

    [Fact]
    public async Task A_delegated_token_is_refused()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => ConnectAsync(TestJwt.CreateDelegatedToken(_person)));
    }

    [Fact]
    public async Task A_request_is_answered_with_chunks_and_done()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);
        var tunnel = factory.Services.GetRequiredService<IDesktopModelTunnel>();

        var heard = Task.Run(async () =>
        {
            var parts = new List<string>();
            await foreach (var data in tunnel.StreamAsync(_person, """{"model":"x","messages":[]}""", CancellationToken.None))
            {
                parts.Add(data);
            }

            return parts;
        });
        var request = await ReceiveAsync(socket);
        Assert.Equal("completion_request", request.GetProperty("type").GetString());
        Assert.Equal("x", request.GetProperty("payload").GetProperty("model").GetString());
        var id = request.GetProperty("requestId").GetString();
        await SendAsync(socket, new { type = "chunk", requestId = id, delta = "Cześć" });
        await SendAsync(socket, new { type = "done", requestId = id });

        var parts = await heard.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(2, parts.Count);
        Assert.Equal("Cześć", JsonDocument.Parse(parts[0]).RootElement.GetProperty("choices")[0].GetProperty("delta").GetProperty("content").GetString());
        Assert.Equal("[DONE]", parts[1]);
    }

    [Fact]
    public async Task Dropping_the_socket_fails_the_waiting_request_as_disconnected()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);
        var tunnel = factory.Services.GetRequiredService<IDesktopModelTunnel>();
        var failed = Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            await foreach (var _ in tunnel.StreamAsync(_person, "{}", CancellationToken.None))
            {
            }
        });
        await ReceiveAsync(socket);

        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);

        Assert.Equal("desktop_disconnected", (await failed.WaitAsync(TimeSpan.FromSeconds(15))).Message);
    }

    [Fact]
    public async Task Nobody_connected_means_an_immediate_disconnected_failure()
    {
        var tunnel = factory.Services.GetRequiredService<IDesktopModelTunnel>();
        Assert.Throws<HttpRequestException>(() => tunnel.StreamAsync(Guid.NewGuid(), "{}", CancellationToken.None));
        await Task.CompletedTask;
    }

    [Fact]
    public void A_closing_old_socket_does_not_remove_the_newer_connection()
    {
        var registry = new DesktopModelRegistry();
        using var older = new DesktopModelConnection(WebSocket.CreateFromStream(new MemoryStream(), false, null, TimeSpan.Zero));
        using var newer = new DesktopModelConnection(WebSocket.CreateFromStream(new MemoryStream(), false, null, TimeSpan.Zero));
        registry.Add(_person, older);
        registry.Add(_person, newer);

        Assert.False(registry.Remove(_person, older.Id));
        Assert.True(registry.Remove(_person, newer.Id));
    }

    [Fact]
    public async Task Evict_closes_the_connection()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);
        var presence = factory.Services.GetRequiredService<IDesktopPresence>();

        presence.Evict(_person);

        Assert.False(presence.IsConnected(_person));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var received = await socket.ReceiveAsync(new byte[16], timeout.Token);
        Assert.Equal(WebSocketMessageType.Close, received.MessageType);
    }
}

using System.Net;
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
    public async Task A_satellite_token_is_refused_with_403()
    {
        var response = await GetAsync(TestJwt.CreateDeviceToken(_person, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("jarvis.model_link_person_only", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_delegated_token_is_refused_with_403()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(TestJwt.CreateDelegatedToken(_person))).StatusCode);
    }

    [Fact]
    public async Task A_connected_apps_token_is_refused_with_403()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(TestJwt.CreateAppToken(_person, JarvisFactory.Resource, "some-app"))).StatusCode);
    }

    [Fact]
    public async Task No_token_is_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(null)).StatusCode);
    }

    [Fact]
    public async Task A_first_party_token_with_a_client_id_connects()
    {
        using var socket = await ConnectAsync(TestJwt.CreateTokenWithClient(_person, "homeapps-desktop"));

        Assert.Equal("ready", (await ReceiveAsync(socket)).GetProperty("type").GetString());
    }

    [Fact]
    public async Task A_consent_request_reaches_the_connected_computer()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);
        var presence = factory.Services.GetRequiredService<IDesktopPresence>();
        var household = Guid.NewGuid();

        await presence.NotifyConsentRequestAsync(_person, household, "Dom", CancellationToken.None);

        var frame = await ReceiveAsync(socket);
        Assert.Equal("consent_request", frame.GetProperty("type").GetString());
        Assert.Equal(household.ToString(), frame.GetProperty("householdId").GetString());
        Assert.Equal("Dom", frame.GetProperty("householdName").GetString());
    }

    [Fact]
    public async Task A_frame_with_a_type_that_is_not_text_does_not_break_the_link()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);

        await SendAsync(socket, new { type = 123 });
        await SendAsync(socket, new { type = "hello", model = "m" });

        var presence = factory.Services.GetRequiredService<IDesktopPresence>();
        await WaitAsync(() => presence.ModelName(_person) is not null);
        Assert.Equal("m", presence.ModelName(_person));
    }

    private async Task<HttpResponseMessage> GetAsync(string? token)
    {
        using var client = factory.CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        return await client.GetAsync("/jarvis/model-link");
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

    [Fact]
    public async Task An_error_frame_fails_that_request_with_the_code_the_computer_sent()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);
        var tunnel = factory.Services.GetRequiredService<IDesktopModelTunnel>();
        var failed = Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            await foreach (var _ in tunnel.StreamAsync(_person, """{"model":"x","messages":[]}""", CancellationToken.None))
            {
            }
        });

        var request = await ReceiveAsync(socket);
        var id = request.GetProperty("requestId").GetString();
        await SendAsync(socket, new { type = "error", requestId = id, code = "model_unavailable", detail = "Ollama is not running" });

        Assert.Equal("model_unavailable", (await failed.WaitAsync(TimeSpan.FromSeconds(15))).Message);
    }

    [Fact]
    public async Task A_chunk_with_tool_calls_reaches_the_caller_as_an_OpenAI_delta()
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

        var id = (await ReceiveAsync(socket)).GetProperty("requestId").GetString();
        await SendAsync(socket, new { type = "chunk", requestId = id, toolCalls = new[] { new { index = 0, id = "call_1", type = "function", function = new { name = "lights_on", arguments = "{}" } } } });
        await SendAsync(socket, new { type = "done", requestId = id });

        var parts = await heard.WaitAsync(TimeSpan.FromSeconds(15));
        var call = JsonDocument.Parse(parts[0]).RootElement.GetProperty("choices")[0].GetProperty("delta").GetProperty("tool_calls")[0];
        Assert.Equal("lights_on", call.GetProperty("function").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Concurrent_requests_on_one_socket_are_answered_each_to_its_own_caller()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);
        var tunnel = factory.Services.GetRequiredService<IDesktopModelTunnel>();
        Task<List<string>> Ask(string word) => Task.Run(async () =>
        {
            var parts = new List<string>();
            await foreach (var data in tunnel.StreamAsync(_person, $"{{\"model\":\"{word}\",\"messages\":[]}}", CancellationToken.None))
            {
                parts.Add(data);
            }

            return parts;
        });
        var first = Ask("first");
        var second = Ask("second");

        var ids = new Dictionary<string, string>();
        for (var i = 0; i < 2; i++)
        {
            var request = await ReceiveAsync(socket);
            ids[request.GetProperty("payload").GetProperty("model").GetString()!] = request.GetProperty("requestId").GetString()!;
        }

        // Answer in the opposite order; each caller must still get only its own text.
        await SendAsync(socket, new { type = "chunk", requestId = ids["second"], delta = "B" });
        await SendAsync(socket, new { type = "chunk", requestId = ids["first"], delta = "A" });
        await SendAsync(socket, new { type = "done", requestId = ids["first"] });
        await SendAsync(socket, new { type = "done", requestId = ids["second"] });

        var firstParts = await first.WaitAsync(TimeSpan.FromSeconds(15));
        var secondParts = await second.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal("A", JsonDocument.Parse(firstParts[0]).RootElement.GetProperty("choices")[0].GetProperty("delta").GetProperty("content").GetString());
        Assert.Equal("B", JsonDocument.Parse(secondParts[0]).RootElement.GetProperty("choices")[0].GetProperty("delta").GetProperty("content").GetString());
        Assert.Equal("[DONE]", firstParts[^1]);
        Assert.Equal("[DONE]", secondParts[^1]);
    }

    [Fact]
    public async Task Cancelling_the_caller_sends_completion_cancel_for_that_request()
    {
        using var socket = await ConnectAsync(TestJwt.CreateToken(_person));
        await ReceiveAsync(socket);
        var tunnel = factory.Services.GetRequiredService<IDesktopModelTunnel>();
        using var cancel = new CancellationTokenSource();
        var abandoned = Task.Run(async () =>
        {
            await foreach (var _ in tunnel.StreamAsync(_person, """{"model":"x","messages":[]}""", cancel.Token))
            {
            }
        });

        var id = (await ReceiveAsync(socket)).GetProperty("requestId").GetString();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned.WaitAsync(TimeSpan.FromSeconds(15)));
        var frame = await ReceiveAsync(socket);
        Assert.Equal("completion_cancel", frame.GetProperty("type").GetString());
        Assert.Equal(id, frame.GetProperty("requestId").GetString());
    }
}

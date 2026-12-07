using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Jarvis.Infrastructure.ModelLink;

/// <summary>
/// One person's computer on <c>/jarvis/model-link</c> (jarvis-model-per-scope 4.2, 4.3): requests go out as
/// <c>completion_request</c> frames, the answers come back as <c>chunk</c>, <c>done</c> or <c>error</c> frames tagged with the
/// request id. Writes are serialised; the receive loop demultiplexes into one channel per request.
/// </summary>
public sealed class DesktopModelConnection(WebSocket socket) : IDisposable
{
    private readonly ConcurrentDictionary<Guid, Channel<string>> _pending = new();
    private readonly SemaphoreSlim _write = new(1, 1);

    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>The model name from the hello frame, or <c>null</c>.</summary>
    public string? ModelName { get; private set; }

    public bool IsOpen => socket.State == WebSocketState.Open;

    /// <summary>Reads frames until the socket closes; every request still waiting then fails with <c>desktop_disconnected</c>.</summary>
    public async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                using var message = new MemoryStream();
                WebSocketReceiveResult received;
                do
                {
                    received = await socket.ReceiveAsync(buffer, cancellationToken);
                    if (received.MessageType == WebSocketMessageType.Close)
                    {
                        return;
                    }

                    message.Write(buffer, 0, received.Count);
                }
                while (!received.EndOfMessage);

                if (received.MessageType == WebSocketMessageType.Text)
                {
                    Handle(message.ToArray());
                }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
        finally
        {
            FailPending();
        }
    }

    /// <summary>Sends the body and yields the <c>data:</c> payloads of the answer; <c>[DONE]</c> ends it.</summary>
    /// <exception cref="HttpRequestException">The computer dropped or reported an error.</exception>
    public async IAsyncEnumerable<string> StreamAsync(string requestJson, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var requestId = Guid.NewGuid();
        var channel = Channel.CreateUnbounded<string>();
        _pending[requestId] = channel;
        var finished = false;
        try
        {
            var request = new JsonObject
            {
                ["type"] = "completion_request",
                ["requestId"] = requestId.ToString(),
                ["payload"] = JsonNode.Parse(requestJson),
            };
            await SendAsync(request.ToJsonString(), cancellationToken);
            await foreach (var data in channel.Reader.ReadAllAsync(cancellationToken))
            {
                if (data == "[DONE]")
                {
                    finished = true;
                    yield return data;
                    yield break;
                }

                yield return data;
            }

            // The channel closed without done: the socket died.
            finished = true;
            throw new HttpRequestException("desktop_disconnected");
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
            if (!finished && IsOpen)
            {
                // Timed out or abandoned: tell the computer to stop generating.
                try
                {
                    await SendAsync(new JsonObject { ["type"] = "completion_cancel", ["requestId"] = requestId.ToString() }.ToJsonString(), CancellationToken.None);
                }
                catch (Exception e) when (e is WebSocketException or ObjectDisposedException or InvalidOperationException)
                {
                }
            }
        }
    }

    public Task SendAsync(string json, CancellationToken cancellationToken) => SendCoreAsync(Encoding.UTF8.GetBytes(json), cancellationToken);

    public async Task CloseAsync()
    {
        try
        {
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "evicted", timeout.Token);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    public void Dispose() => _write.Dispose();

    private async Task SendCoreAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        await _write.WaitAsync(cancellationToken);
        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken);
        }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException or InvalidOperationException)
        {
            throw new HttpRequestException("desktop_disconnected", e);
        }
        finally
        {
            _write.Release();
        }
    }

    private void Handle(byte[] bytes)
    {
        JsonObject? frame;
        try
        {
            frame = JsonNode.Parse(bytes) as JsonObject;
        }
        catch (JsonException)
        {
            return;
        }

        switch (frame?["type"]?.GetValue<string>())
        {
            case "hello":
                ModelName = frame["model"] is JsonValue model && model.TryGetValue<string>(out var name) && !string.IsNullOrWhiteSpace(name) ? name.Trim() : null;
                break;
            case "chunk" when Pending(frame) is { } channel:
                if (ChunkData(frame) is { } data)
                {
                    channel.Writer.TryWrite(data);
                }

                break;
            case "done" when Pending(frame) is { } channel:
                channel.Writer.TryWrite("[DONE]");
                channel.Writer.TryComplete();
                break;
            case "error" when Pending(frame) is { } channel:
                channel.Writer.TryComplete(new HttpRequestException(frame["code"]?.ToString() ?? "desktop_error"));
                break;
        }
    }

    private Channel<string>? Pending(JsonObject frame) =>
        Guid.TryParse(frame["requestId"]?.ToString(), out var id) && _pending.TryGetValue(id, out var channel) ? channel : null;

    // The computer may send the OpenAI chunk as it is ("data") or only the pieces ("delta", "toolCalls").
    private static string? ChunkData(JsonObject frame)
    {
        if (frame["data"] is { } raw)
        {
            return raw is JsonValue value && value.TryGetValue<string>(out var text) ? text : raw.ToJsonString();
        }

        var delta = new JsonObject();
        if (frame["delta"] is JsonValue content)
        {
            delta["content"] = content.DeepClone();
        }

        if (frame["toolCalls"] is JsonArray calls)
        {
            delta["tool_calls"] = calls.DeepClone();
        }

        return delta.Count == 0 ? null : new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = delta }) }.ToJsonString();
    }

    private void FailPending()
    {
        foreach (var (_, channel) in _pending)
        {
            channel.Writer.TryComplete(new HttpRequestException("desktop_disconnected"));
        }
    }
}

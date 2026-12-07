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
    private readonly ConcurrentDictionary<Guid, Channel<string?>> _pending = new();
    private readonly SemaphoreSlim _write = new(1, 1);
    private const int MaxMessageBytes = 1024 * 1024;
    private int _closed;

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
                    if (message.Length > MaxMessageBytes)
                    {
                        await CloseAsync(WebSocketCloseStatus.MessageTooBig, "too big");
                        return;
                    }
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
        var channel = Channel.CreateUnbounded<string?>();
        _pending[requestId] = channel;
        var finished = false;
        var sent = false;
        try
        {
            if (Volatile.Read(ref _closed) != 0)
            {
                finished = true;
                throw new HttpRequestException("desktop_disconnected");
            }

            var request = new JsonObject
            {
                ["type"] = "completion_request",
                ["requestId"] = requestId.ToString(),
                ["payload"] = JsonNode.Parse(requestJson),
            };
            await SendAsync(request.ToJsonString(), cancellationToken);
            sent = true;
            var reader = channel.Reader.ReadAllAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
            try
            {
                while (true)
                {
                    bool more;
                    try
                    {
                        more = await reader.MoveNextAsync();
                    }
                    catch (HttpRequestException)
                    {
                        // The computer said it failed (or dropped): nothing left to cancel.
                        finished = true;
                        throw;
                    }

                    if (!more)
                    {
                        break;
                    }

                    if (reader.Current is not { } data)
                    {
                        finished = true;
                        yield return "[DONE]";
                        yield break;
                    }

                    yield return data;
                }
            }
            finally
            {
                await reader.DisposeAsync();
            }

            // The channel closed without done: the socket died.
            finished = true;
            throw new HttpRequestException("desktop_disconnected");
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
            if (sent && !finished && IsOpen)
            {
                // Timed out or abandoned: tell the computer to stop generating.
                try
                {
                    await SendAsync(new JsonObject { ["type"] = "completion_cancel", ["requestId"] = requestId.ToString() }.ToJsonString(), CancellationToken.None);
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException or WebSocketException or ObjectDisposedException or InvalidOperationException)
                {
                }
            }
        }
    }

    public Task SendAsync(string json, CancellationToken cancellationToken) => SendCoreAsync(Encoding.UTF8.GetBytes(json), cancellationToken);

    public async Task CloseAsync(WebSocketCloseStatus status = WebSocketCloseStatus.NormalClosure, string? reason = null)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await _write.WaitAsync(timeout.Token);
            try
            {
                if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    await socket.CloseOutputAsync(status, reason, timeout.Token);
                }
            }
            finally
            {
                _write.Release();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    // The semaphore is left to the GC: a request may still be sending when the socket closes.
    public void Dispose()
    {
    }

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

        if (frame?["type"] is not JsonValue typeNode || !typeNode.TryGetValue<string>(out var type))
        {
            return;
        }

        switch (type)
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
                channel.Writer.TryWrite(null);
                channel.Writer.TryComplete();
                break;
            case "error" when Pending(frame) is { } channel:
                channel.Writer.TryComplete(new HttpRequestException(frame["code"]?.ToString() ?? "desktop_error"));
                break;
        }
    }

    private Channel<string?>? Pending(JsonObject frame) =>
        Guid.TryParse(frame["requestId"]?.ToString(), out var id) && _pending.TryGetValue(id, out var channel) ? channel : null;

    // ADR 4.2: a piece of text ("delta"), tool calls ("toolCalls") or the OpenAI chunk's "choices"; anything else is dropped.
    private static string? ChunkData(JsonObject frame)
    {
        if (frame["choices"] is JsonArray choices)
        {
            return new JsonObject { ["choices"] = choices.DeepClone() }.ToJsonString();
        }

        var delta = new JsonObject();
        if (frame["delta"] is JsonValue content && content.TryGetValue<string>(out var text))
        {
            delta["content"] = text;
        }

        if (frame["toolCalls"] is JsonArray calls)
        {
            delta["tool_calls"] = calls.DeepClone();
        }

        return delta.Count == 0 ? null : new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = delta }) }.ToJsonString();
    }

    private void FailPending()
    {
        Interlocked.Exchange(ref _closed, 1);
        foreach (var (_, channel) in _pending)
        {
            channel.Writer.TryComplete(new HttpRequestException("desktop_disconnected"));
        }
    }
}

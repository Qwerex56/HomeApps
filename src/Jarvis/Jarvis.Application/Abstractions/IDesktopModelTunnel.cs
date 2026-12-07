namespace Jarvis.Application.Abstractions;

/// <summary>A person's computer as a model, over its outgoing connection (jarvis-model-per-scope 2.12); the connection itself is built in the tunnel stage.</summary>
public interface IDesktopModelTunnel
{
    /// <summary>Sends the chat completions body and yields the <c>data:</c> payloads of the streamed answer (<c>[DONE]</c> ends it).</summary>
    /// <exception cref="HttpRequestException">The computer is not connected or dropped.</exception>
    IAsyncEnumerable<string> StreamAsync(Guid userId, string requestJson, CancellationToken cancellationToken);
}

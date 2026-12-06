using System.Net;
using System.Text;

namespace Jarvis.Api.Tests;

/// <summary>Every request answers with the same JSON, as a plugin's manifest.</summary>
internal sealed class ManifestClients(string json) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new Handler(json));

    private sealed class Handler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }
}

using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Tests;

internal sealed class FakeAutomationWebhooks : IAutomationWebhooks
{
    public List<(Uri Url, string Body)> Posted { get; } = [];

    public string? Error { get; set; }

    public Task<string?> PostAsync(Uri url, string body, CancellationToken cancellationToken)
    {
        Posted.Add((url, body));
        return Task.FromResult(Error);
    }
}

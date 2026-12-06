using System.Text;
using Jarvis.Application.Abstractions;
using Jarvis.Infrastructure.Events;

namespace Jarvis.Infrastructure.Automations;

/// <summary>An automation's POST, over the same guarded connection as the event webhooks (public https only, no redirects).</summary>
internal sealed class AutomationWebhooks(IHttpClientFactory clients, ISsrfGuard ssrf) : IAutomationWebhooks
{
    public async Task<string?> PostAsync(Uri url, string body, CancellationToken cancellationToken)
    {
        if (!ssrf.Allows(url))
        {
            return "The address is not a public https one.";
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        try
        {
            using var client = clients.CreateClient(WebhookSender.HttpClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return response.IsSuccessStatusCode ? null : $"The receiver answered {(int)response.StatusCode}.";
        }
        catch (HttpRequestException exception)
        {
            return exception.Message;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return "The receiver did not answer in time.";
        }
    }
}

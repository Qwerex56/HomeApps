using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// household-events 2.15: the signed POST. <c>X-HomeApps-Signature</c> is HMAC-SHA256 of <c>timestamp.body</c> with the
/// webhook's secret.
/// </summary>
internal sealed class WebhookSender(IHttpClientFactory clients, TimeProvider time) : IWebhookSender
{
    public const string HttpClientName = "event-webhooks";

    public async Task<string?> SendAsync(Uri url, string secret, Guid eventId, string body, CancellationToken cancellationToken)
    {
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-HomeApps-Event-Id", eventId.ToString());
        request.Headers.Add("X-HomeApps-Timestamp", timestamp);
        request.Headers.Add("X-HomeApps-Signature", Sign(secret, timestamp, body));
        try
        {
            using var client = clients.CreateClient(HttpClientName);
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

    internal static string Sign(string secret, string timestamp, string body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
}

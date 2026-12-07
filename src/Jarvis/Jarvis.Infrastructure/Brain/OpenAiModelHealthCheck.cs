using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Jarvis.Application.Abstractions;
using Jarvis.Infrastructure.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jarvis.Infrastructure.Brain;

/// <summary>
/// At start, and after an admin saves the settings: asks the model API for its models and logs a critical error when it
/// does not answer, so a wrong URL or key shows up in the logs at once instead of at the first question. Never stops
/// the service from starting. <see cref="CheckAsync"/> is also what the admin's "test connection" runs.
/// </summary>
public sealed partial class OpenAiModelHealthCheck(
    HttpClient http, IServiceScopeFactory scopes, ILogger<OpenAiModelHealthCheck> logger,
    IHttpClientFactory? scopedClients = null, IDesktopModelTunnel? tunnel = null) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ILlmConnection>().CurrentAsync(cancellationToken);
        await CheckAsync(settings, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The server's own model (no address guard: a local Ollama works).</summary>
    public Task<LlmCheckResult> CheckAsync(OpenAiChatOptions settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return CheckAsync(http, settings.BaseUrl, settings.Model, settings.ApiKey, settings.Timeout, cancellationToken);
    }

    /// <summary>
    /// A model of a household or an account: over the guarded client (or the computer's tunnel). An address the guard
    /// refuses is not a result but <see cref="SsrfBlockedException"/>, which the API answers as <c>jarvis.llm_ssrf_blocked</c>.
    /// </summary>
    /// <exception cref="SsrfBlockedException">The address is not a public one.</exception>
    public async Task<LlmCheckResult> CheckAsync(ResolvedModelTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Kind is ScopeKind.HouseholdDesktop or ScopeKind.AccountDesktop)
        {
            return await CheckDesktopAsync(target, cancellationToken);
        }

        var client = scopedClients?.CreateClient(ScopedHttpClientName) ?? throw new InvalidOperationException("No client for scoped models.");
        try
        {
            return await CheckAsync(client, target.BaseUrl, target.Model, target.ApiKey, target.Timeout, cancellationToken);
        }
        catch (HttpRequestException exception) when (exception is not SsrfBlockedException && SsrfBlockedException.IsBlocked(exception))
        {
            // The handler wraps what the connect callback threw: the caller gets the guard's own exception.
            throw new SsrfBlockedException(exception.InnerException!.Message);
        }
    }

    public const string ScopedHttpClientName = "jarvis-scoped-model";

    private async Task<LlmCheckResult> CheckAsync(
        HttpClient client, string baseUrl, string model, string? apiKey, TimeSpan timeoutAfter, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(model))
        {
            LogNotConfigured();
            return new LlmCheckResult(false, false, "not configured");
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(timeoutAfter);
            using var models = new HttpRequestMessage(HttpMethod.Get, baseUrl.TrimEnd('/') + "/models");
            Authorize(models, apiKey);
            using (var response = await client.SendAsync(models, timeout.Token))
            {
                response.EnsureSuccessStatusCode();
            }

            // Tool calling is what JARVIS needs: one tiny call with one tool; a model that refuses tools answers 400 or 422.
            using var ping = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + "/chat/completions")
            {
                Content = new StringContent(ToolPingBody(model).ToJsonString(), Encoding.UTF8, "application/json"),
            };
            Authorize(ping, apiKey);
            using var answer = await client.SendAsync(ping, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (answer.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity)
            {
                return new LlmCheckResult(false, false, "tools not supported");
            }

            answer.EnsureSuccessStatusCode();
            return new LlmCheckResult(true, true, null);
        }
        catch (Exception exception) when ((exception is HttpRequestException or UriFormatException or InvalidOperationException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            && !SsrfBlockedException.IsBlocked(exception))
        {
            LogUnavailable(exception);
            return new LlmCheckResult(false, false, exception switch
            {
                HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
                HttpRequestException => "unreachable",
                OperationCanceledException => "timeout",
                _ => "invalid URL",
            });
        }
    }

    private async Task<LlmCheckResult> CheckDesktopAsync(ResolvedModelTarget target, CancellationToken cancellationToken)
    {
        if (tunnel is null || target.DesktopUserId is not { } user)
        {
            return new LlmCheckResult(false, false, "not configured");
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(target.Timeout);
            var body = ToolPingBody(target.Model);
            body["stream"] = true;
            await foreach (var _ in tunnel.StreamAsync(user, body.ToJsonString(), timeout.Token))
            {
                return new LlmCheckResult(true, true, null);
            }

            return new LlmCheckResult(false, false, "unreachable");
        }
        catch (Exception exception) when (exception is HttpRequestException || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(exception);
            return new LlmCheckResult(false, false, exception is OperationCanceledException ? "timeout" : "unreachable");
        }
    }

    private static JsonObject ToolPingBody(string model) => new()
    {
        ["model"] = model,
        ["max_tokens"] = 8,
        ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "ping" }),
        ["tools"] = new JsonArray(new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = "ping",
                ["description"] = "Does nothing.",
                ["parameters"] = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            },
        }),
    };

    private static void Authorize(HttpRequestMessage request, string? apiKey)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "JARVIS has no model: BaseUrl or Model is empty (settings in the admin panel or Jarvis:OpenAi), he will say he is switched off.")]
    private partial void LogNotConfigured();

    [LoggerMessage(Level = LogLevel.Critical, Message = "JARVIS model unavailable or lacks tool calling support")]
    private partial void LogUnavailable(Exception exception);
}

using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Application.Abstractions;
using Jarvis.Infrastructure.Gateway;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Jarvis.Infrastructure.Brain;

/// <summary>
/// Talks to an OpenAI-compatible chat completions API (streamed) and runs the tool-calling loop up to
/// <see cref="OpenAiChatOptions.MaxTurns"/>: the tools are the gateway's, listed and called over MCP with the person's
/// delegated token and the run's id in <c>X-Jarvis-Run</c> (no reference to the API project).
/// </summary>
internal sealed partial class OpenAiChatBrain(
    IHttpClientFactory httpClients, ILoggerFactory loggers, ILlmConnection connection, ILogger<OpenAiChatBrain> logger,
    IDesktopModelTunnel? tunnel = null) : IAssistantBrain
{
    public const string HttpClientName = "jarvis-model";
    public const string ScopedHttpClientName = OpenAiModelHealthCheck.ScopedHttpClientName;
    public const string Unavailable = "JARVIS jest chwilowo niedostępny";

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        var settings = await connection.CurrentAsync(cancellationToken);
        return !string.IsNullOrWhiteSpace(settings.BaseUrl) && !string.IsNullOrWhiteSpace(settings.Model);
    }

    public async IAsyncEnumerable<BrainEvent> RunAsync(BrainRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = await connection.CurrentAsync(cancellationToken);
        var chain = request.Chain is { Count: > 0 } given
            ? given
            : [new ResolvedModelTarget(ScopeKind.Server, settings.BaseUrl, settings.Model, settings.ApiKey, settings.Timeout, null, true)];
        McpClient? gateway = null;
        IList<McpClientTool> tools = [];
        var unreachable = false;
        try
        {
            using var connecting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connecting.CancelAfter(settings.Timeout);
            gateway = await ConnectAsync(settings, request, connecting.Token);
            tools = await gateway.ListToolsAsync(cancellationToken: connecting.Token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(exception);
            unreachable = true;
        }

        if (unreachable)
        {
            if (gateway is not null)
            {
                await gateway.DisposeAsync();
            }

            yield return new BrainFinished(Unavailable, null, null);
            yield break;
        }

        await using var client = gateway!;
        var messages = Messages(request.SystemPrompt, request.Prompt);
        var readOnly = tools.Where(t => t.ProtocolTool.Annotations?.ReadOnlyHint == true).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        await foreach (var said in LoopAsync(
            chain, messages, ToolList(tools), readOnly, (name, arguments, ct) => CallAsync(client, name, arguments, ct),
            settings.MaxTurns, cancellationToken))
        {
            yield return said;
        }
    }

    internal static JsonArray Messages(string system, string prompt) =>
    [
        new JsonObject { ["role"] = "system", ["content"] = system },
        new JsonObject { ["role"] = "user", ["content"] = prompt },
    ];

    /// <summary>The tool loop itself, whoever offers and carries out the tools.</summary>
    internal async IAsyncEnumerable<BrainEvent> LoopAsync(
        IReadOnlyList<ResolvedModelTarget> chain, JsonArray messages, JsonArray toolList, IReadOnlySet<string> readOnly,
        Func<string, string, CancellationToken, Task<string>> callTool, int maxTurns,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var answer = new StringBuilder();
        var done = new Dictionary<string, string>();
        ResolvedModelTarget? active = null;
        string? note = null;
        for (var turn = 0; turn < Math.Max(1, maxTurns); turn++)
        {
            var calls = new SortedDictionary<int, ToolCallBuilder>();
            var text = new StringBuilder();
            // Only the first turn may change the model, and only before a word or a tool call came: after that one model answers to the end (2.4).
            var candidates = turn == 0 ? chain : [active!];
            var succeeded = false;
            for (var index = 0; index < candidates.Count && !succeeded; index++)
            {
                var candidate = candidates[index];
                calls.Clear();
                text.Clear();
                var failed = false;
                var stream = StreamAsync(candidate, messages, toolList, cancellationToken).GetAsyncEnumerator(cancellationToken);
                try
                {
                    while (true)
                    {
                        try
                        {
                            if (!await stream.MoveNextAsync())
                            {
                                break;
                            }
                        }
                        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException
                            && !cancellationToken.IsCancellationRequested)
                        {
                            LogFailed(exception);
                            failed = true;
                            break;
                        }

                        var delta = stream.Current;
                        if (!string.IsNullOrEmpty(delta.Text))
                        {
                            text.Append(delta.Text);
                            yield return new BrainText(delta.Text);
                        }

                        if (delta.CallIndex is { } callIndex)
                        {
                            if (!calls.TryGetValue(callIndex, out var call))
                            {
                                calls[callIndex] = call = new ToolCallBuilder();
                            }

                            call.Add(delta);
                        }
                    }
                }
                finally
                {
                    await stream.DisposeAsync();
                }

                if (!failed)
                {
                    succeeded = true;
                    if (turn == 0)
                    {
                        active = candidate;
                        note = index > 0 ? FallbackNote(chain[0], candidate) : null;
                    }

                    break;
                }

                if (turn > 0 || text.Length > 0 || calls.Count > 0)
                {
                    yield return new BrainFinished(Unavailable, candidate.Model, null);
                    yield break;
                }
            }

            if (!succeeded)
            {
                yield return new BrainFinished(Unavailable, null, null);
                yield break;
            }

            answer.Append(text);
            if (calls.Count == 0)
            {
                yield return new BrainFinished(answer.ToString(), active!.Model, null, active.Kind.ToString(), note);
                yield break;
            }

            var assistant = new JsonObject { ["role"] = "assistant", ["content"] = text.Length == 0 ? null : text.ToString() };
            var wire = new JsonArray();
            foreach (var call in calls.Values)
            {
                wire.Add(new JsonObject
                {
                    ["id"] = call.Id,
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = call.Name, ["arguments"] = call.Arguments.ToString() },
                });
            }

            assistant["tool_calls"] = wire;
            messages.Add(assistant);
            foreach (var call in calls.Values)
            {
                // A mutating call again in the same run, after it succeeded (reads are always fresh): not executed twice (no second ToolCall row).
                var key = call.Name + "\n" + Normalized(call.Arguments.ToString());
                string content;
                if (!readOnly.Contains(call.Name) && done.TryGetValue(key, out var earlier))
                {
                    content = $"{earlier}\n(To już zostało zrobione. Nie wywołuj tego ponownie; odpowiedz użytkownikowi.)";
                }
                else
                {
                    content = await callTool(call.Name, call.Arguments.ToString(), cancellationToken);
                    if (!readOnly.Contains(call.Name) && !content.StartsWith("Błąd:", StringComparison.Ordinal))
                    {
                        done[key] = content;
                    }
                }

                messages.Add(new JsonObject { ["role"] = "tool", ["tool_call_id"] = call.Id, ["content"] = content });
            }
        }

        // The turn limit ran out with tool calls still unresolved: no half answer.
        yield return new BrainFinished(Unavailable, active?.Model, null);
    }

    private async Task<McpClient> ConnectAsync(OpenAiChatOptions settings, BrainRequest request, CancellationToken cancellationToken)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(settings.GatewayUrl),
                Name = "homeapps",
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string>
                {
                    ["Authorization"] = $"Bearer {request.GatewayToken}",
                    [RunHeader.Name] = request.RunId.ToString(),
                },
            },
            httpClients.CreateClient(SourceConnector.HttpClientName),
            loggers,
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
    }

    private static JsonArray ToolList(IList<McpClientTool> tools) =>
        ToolList(tools.Select(t => (t.Name, (string?)t.Description, t.JsonSchema)));

    internal static JsonArray ToolList(IEnumerable<(string Name, string? Description, JsonElement Schema)> tools)
    {
        var list = new JsonArray();
        foreach (var (name, description, schema) in tools)
        {
            list.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = name,
                    ["description"] = description,
                    ["parameters"] = JsonNode.Parse(schema.GetRawText()),
                },
            });
        }

        return list;
    }

    private static string Normalized(string arguments)
    {
        try
        {
            return Sorted(JsonNode.Parse(arguments.Length == 0 ? "{}" : arguments))?.ToJsonString() ?? "null";
        }
        catch (JsonException)
        {
            return arguments;
        }
    }

    private static JsonNode? Sorted(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value?.DeepClone())))),
        JsonArray a => new JsonArray(a.Select(i => Sorted(i?.DeepClone())).ToArray()),
        _ => node?.DeepClone(),
    };

    private static async Task<string> CallAsync(McpClient client, string name, string json, CancellationToken cancellationToken)
    {
        try
        {
            var arguments = json.Length == 0
                ? new Dictionary<string, object?>()
                : JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? [];
            var result = await client.CallToolAsync(name, arguments, cancellationToken: cancellationToken);
            var text = string.Join('\n', result.Content.OfType<TextContentBlock>().Select(b => b.Text));
            return result.IsError == true ? $"Błąd: {text}" : text;
        }
        catch (Exception exception) when (exception is McpException or JsonException)
        {
            return $"Błąd: {exception.Message}";
        }
    }

    private async IAsyncEnumerable<Delta> StreamAsync(
        ResolvedModelTarget target, JsonArray messages, JsonArray tools, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(target.Timeout);
        var body = new JsonObject { ["model"] = target.Model, ["stream"] = true, ["messages"] = JsonNode.Parse(messages.ToJsonString()) };
        if (tools.Count > 0)
        {
            body["tools"] = JsonNode.Parse(tools.ToJsonString());
        }

        if (target.Kind is ScopeKind.HouseholdDesktop or ScopeKind.AccountDesktop)
        {
            if (tunnel is null || target.DesktopUserId is not { } desktopUser)
            {
                throw new HttpRequestException("desktop_disconnected");
            }

            await foreach (var data in tunnel.StreamAsync(desktopUser, body.ToJsonString(), timeout.Token))
            {
                if (data == "[DONE]")
                {
                    yield break;
                }

                foreach (var delta in Parse(data))
                {
                    yield return delta;
                }
            }

            yield break;
        }

        using var http = new HttpRequestMessage(HttpMethod.Post, target.BaseUrl.TrimEnd('/') + "/chat/completions")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(target.ApiKey))
        {
            http.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.ApiKey);
        }

        // The server's model keeps its plain client; the guarded one (no redirects, public addresses only) is for the others.
        using var response = await httpClients.CreateClient(target.Kind == ScopeKind.Server ? HttpClientName : ScopedHttpClientName)
            .SendAsync(http, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timeout.Token));
        while (await reader.ReadLineAsync(timeout.Token) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var data = line[5..].Trim();
            if (data.Length == 0)
            {
                continue;
            }

            if (data == "[DONE]")
            {
                yield break;
            }

            foreach (var delta in Parse(data))
            {
                yield return delta;
            }
        }
    }

    private static IEnumerable<Delta> Parse(string data)
    {
            using var chunk = JsonDocument.Parse(data);
            if (!chunk.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0
                || !choices[0].TryGetProperty("delta", out var delta) || delta.ValueKind != JsonValueKind.Object)
            {
                yield break;
            }

            if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String && content.GetString() is { Length: > 0 } piece)
            {
                yield return new Delta(piece, null, null, null, null);
            }

            if (delta.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
            {
                foreach (var call in calls.EnumerateArray())
                {
                    var function = call.TryGetProperty("function", out var f) ? f : default;
                    yield return new Delta(
                        null,
                        call.TryGetProperty("index", out var index) && index.ValueKind == JsonValueKind.Number ? index.GetInt32() : 0,
                        call.TryGetProperty("id", out var id) ? id.GetString() : null,
                        function.ValueKind == JsonValueKind.Object && function.TryGetProperty("name", out var name) ? name.GetString() : null,
                        function.ValueKind == JsonValueKind.Object && function.TryGetProperty("arguments", out var arguments) ? arguments.GetString() : null);
                }
            }
    }

    /// <summary>E.g. "Odpowiada model serwera, model domu jest niedostępny": the first link of the chain failed, a later one answered (not read aloud).</summary>
    private static string FallbackNote(ResolvedModelTarget failed, ResolvedModelTarget answering) =>
        $"Odpowiada {Label(answering.Kind)}, {Label(failed.Kind)} jest niedostępny";

    private static string Label(ScopeKind kind) => kind switch
    {
        ScopeKind.Household => "model domu",
        ScopeKind.Account => "model konta",
        ScopeKind.HouseholdDesktop => "komputer członka domu",
        ScopeKind.AccountDesktop => "Twój komputer",
        _ => "model serwera",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "The model or the gateway did not answer.")]
    private partial void LogFailed(Exception exception);

    private readonly record struct Delta(string? Text, int? CallIndex, string? CallId, string? CallName, string? CallArguments);

    private sealed class ToolCallBuilder
    {
        public string Id { get; private set; } = string.Empty;

        public string Name { get; private set; } = string.Empty;

        public StringBuilder Arguments { get; } = new();

        public void Add(Delta delta)
        {
            Id = delta.CallId ?? Id;
            Name = delta.CallName ?? Name;
            Arguments.Append(delta.CallArguments);
        }
    }
}

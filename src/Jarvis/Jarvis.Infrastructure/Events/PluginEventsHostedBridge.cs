using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using Jarvis.Application.Events;
using Jarvis.Application.Gateway;
using Jarvis.Infrastructure.Automations;
using MassTransit;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// household-events 2.7: for every type in <c>events.publishes</c> of the manifests of <c>HOMEAPPS_PLUGINS</c>, a queue
/// of JARVIS's own bound to that message's exchange. Manifests are read again every 60 seconds, so a plugin that was
/// down, or gained a type in an update, is bound later.
/// </summary>
internal sealed partial class PluginEventsHostedBridge(
    IReceiveEndpointConnector connector, IHttpClientFactory clients, IOptions<GatewayOptions> options,
    IServiceScopeFactory scopes, TimeProvider time, ILogger<PluginEventsHostedBridge> logger) : BackgroundService
{
    public const string HttpClientName = nameof(PluginEventsHostedBridge);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);
    private readonly HashSet<string> _bound = [];

    /// <summary>The described fields per plugin and message, as the manifests said last.</summary>
    private readonly ConcurrentDictionary<string, JsonElement> _schemas = new(StringComparer.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.PluginIds.Any())
        {
            return;
        }

        await Task.Yield();
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            await BindAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task BindAsync(CancellationToken cancellationToken)
    {
        foreach (var pluginId in options.Value.PluginIds)
        {
            try
            {
                using var http = clients.CreateClient(HttpClientName);
                var manifest = await http.GetFromJsonAsync<JsonElement>(
                    $"{options.Value.PluginBaseUrl(pluginId)}/plugins/{pluginId}/manifest", cancellationToken);
                Remember(pluginId, manifest);
                foreach (var typeName in Published(manifest))
                {
                    if (PluginEventTranslation.ExchangeOf(typeName) is { } exchange && !_bound.Contains($"{pluginId}/{exchange}"))
                    {
                        await ConnectAsync(pluginId, typeName, exchange, cancellationToken);
                        _bound.Add($"{pluginId}/{exchange}");
                    }
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogNotBound(pluginId, exception);
            }
        }
    }

    private void Remember(string pluginId, JsonElement manifest)
    {
        var described = PluginManifestSchemas.Of(manifest);
        foreach (var typeName in Published(manifest))
        {
            if (described.TryGetValue(typeName, out var schema))
            {
                _schemas[$"{pluginId}/{typeName}"] = schema.GetProperty("data").Clone();
            }
            else
            {
                _schemas.TryRemove($"{pluginId}/{typeName}", out _);
            }
        }
    }

    private static IEnumerable<string> Published(JsonElement manifest) =>
        manifest.ValueKind == JsonValueKind.Object
        && manifest.TryGetProperty("events", out var events) && events.ValueKind == JsonValueKind.Object
        && events.TryGetProperty("publishes", out var publishes) && publishes.ValueKind == JsonValueKind.Array
            ? [.. publishes.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!)]
            : [];

    private async Task ConnectAsync(string pluginId, string typeName, string exchange, CancellationToken cancellationToken)
    {
        var queue = $"jarvis-plugin-{pluginId}-{typeName.Replace('.', '-')}";
        var handle = connector.ConnectReceiveEndpoint(queue, (_, endpoint) =>
        {
            endpoint.ConfigureConsumeTopology = false;
            // The envelope is read as raw JSON too, whatever content type it arrives with.
            endpoint.ClearSerialization();
            endpoint.UseRawJsonSerializer(RawSerializerOptions.AnyMessageType, isDefault: true);
            switch (endpoint)
            {
                case IRabbitMqReceiveEndpointConfigurator rabbit:
                    rabbit.Bind(exchange);
                    break;
                case IInMemoryReceiveEndpointConfigurator memory:
                    // The in-memory transport (tests, one service alone) names a message's exchange by its URN.
                    memory.Bind($"urn:message:{exchange}");
                    break;
            }

            endpoint.Handler<PluginEnvelope>(context => RecordAsync(pluginId, typeName, context));
        });
        try
        {
            await handle.Ready.WaitAsync(cancellationToken);
        }
        catch
        {
            // Left connected, it would keep its queue's name and every later attempt would fail on it.
            await handle.StopAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task RecordAsync(string pluginId, string typeName, ConsumeContext<PluginEnvelope> context)
    {
        var envelope = context.Message;
        if (PluginEventTranslation.From(pluginId, typeName, envelope.Message, envelope.SentTime ?? time.GetUtcNow(),
                _schemas.TryGetValue($"{pluginId}/{typeName}", out var schema) ? schema : null) is not { } command)
        {
            return;
        }

        command = command with { SourceMessageId = envelope.MessageId ?? context.MessageId };

        // A scope of its own: BusEventRecorded leaves with the bus's serializer, not this endpoint's raw one.
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, context.CancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The events of plugin {PluginId} are not on the bus yet; trying again in a minute.")]
    private partial void LogNotBound(string pluginId, Exception exception);
}

using System.Net.Http.Json;
using System.Text.Json;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Gateway;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jarvis.Infrastructure.Automations;

/// <summary>
/// household-events 2.18: what devices (Devices' internal list), add-ons (HomeMix's internal catalog) and plugins
/// (their manifests) announce, read with JARVIS's service secret after JARVIS has checked the person.
/// </summary>
internal sealed partial class HomeMixCatalogClient(
    IHttpClientFactory clients, IOptions<GatewayOptions> options, ILogger<HomeMixCatalogClient> logger) : ITriggerSources
{
    public const string HttpClientName = nameof(HomeMixCatalogClient);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<DeviceTriggers>> DevicesAsync(Guid householdId, Guid userId, CancellationToken cancellationToken)
    {
        var devices = await GetAsync<List<DeviceModel>>(
            $"{options.Value.DevicesUrl.TrimEnd('/')}/internal/v1/households/{householdId}/devices?user={userId}", cancellationToken);
        return devices is null
            ? []
            : [.. devices.Select(d => new DeviceTriggers(
                d.Id, d.Name,
                [.. (d.Controls ?? []).Concat(d.Sensors ?? []).Select(v => new EventField(v.Name, v.Label ?? v.Name, TypeOf(v.Value)))
                    .DistinctBy(f => f.Name)],
                d.Events ?? []))];
    }

    public async Task<IReadOnlyList<AddonEventType>> AddonsAsync(Guid? householdId, Guid? userId, CancellationToken cancellationToken)
    {
        var query = householdId is { } household ? $"householdId={household}" : $"userId={userId}";
        var addons = await GetAsync<List<AddonModel>>(
            $"{options.Value.HomeMixUrl.TrimEnd('/')}/internal/v1/homemix/events/catalog?{query}", cancellationToken) ?? [];
        var types = addons.Select(a => new AddonEventType(
            a.AddonId, Text(a.AddonName) ?? a.AddonId, a.TargetKind, a.Type, Text(a.Title) ?? a.Type,
            [.. (a.Data ?? []).Select(f => new EventField(f.Key, f.Value.Description ?? f.Key, f.Value.Type))])).ToList();

        // Plugins announce to households and accounts alike; only identifiers of their messages reach the bus.
        foreach (var pluginId in options.Value.PluginIds)
        {
            var manifest = await GetAsync<JsonElement>($"{options.Value.PluginBaseUrl(pluginId)}/plugins/{pluginId}/manifest", cancellationToken);
            if (manifest.ValueKind != JsonValueKind.Object || !manifest.TryGetProperty("events", out var events)
                || events.ValueKind != JsonValueKind.Object || !events.TryGetProperty("publishes", out var publishes)
                || publishes.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var pluginName = manifest.TryGetProperty("name", out var named) ? Text(named) ?? pluginId : pluginId;
            foreach (var typeName in publishes.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString()!))
            {
                if (PluginEventTranslation.ExchangeOf(typeName) is not null)
                {
                    types.Add(new AddonEventType(
                        pluginId, pluginName, householdId is null ? "User" : "Household", PluginEventTranslation.TypeOf(typeName),
                        PluginEventTranslation.TitleOf(typeName), []));
                }
            }
        }

        return types;
    }

    private async Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken)
    {
        try
        {
            var settings = options.Value;
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("X-Client-Id", settings.ClientId);
            request.Headers.Add("X-Client-Secret", settings.ClientSecret);
            using var client = clients.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreadable(url, exception);
            return default;
        }
    }

    private static string TypeOf(JsonElement schema) =>
        schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
            ? type.GetString()!
            : "string";

    /// <summary>A localized text of a manifest: Polish first.</summary>
    private static string? Text(JsonElement text) => text.ValueKind switch
    {
        JsonValueKind.String => text.GetString(),
        JsonValueKind.Object when text.TryGetProperty("pl", out var pl) && pl.ValueKind == JsonValueKind.String => pl.GetString(),
        JsonValueKind.Object when text.TryGetProperty("en", out var en) && en.ValueKind == JsonValueKind.String => en.GetString(),
        _ => null,
    };

    private sealed record DeviceModel(Guid Id, string Name, List<ValueModel>? Controls, List<ValueModel>? Sensors, List<string>? Events);

    private sealed record ValueModel(string Name, string? Label, JsonElement Value);

    private sealed record AddonModel(
        string AddonId, JsonElement AddonName, string TargetKind, string Type, JsonElement Title, Dictionary<string, FieldModel>? Data);

    private sealed record FieldModel(string Type, string? Description);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The catalog source {Url} did not answer; it is left out for now.")]
    private partial void LogUnreadable(string url, Exception exception);
}

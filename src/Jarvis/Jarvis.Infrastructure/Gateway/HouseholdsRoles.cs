using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Gateway;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jarvis.Infrastructure.Gateway;

/// <summary>
/// Households' <c>GET /internal/households/{id}/members</c> with JARVIS's service secret, kept 45 seconds per household
/// and dropped at once when its people change. A 404 (unknown or archived) means nobody; a failure is kept 5 seconds.
/// </summary>
internal sealed partial class HouseholdsRoles(
    IHttpClientFactory clients, IOptions<GatewayOptions> options, IMemoryCache cache, ILogger<HouseholdsRoles> logger) : IHouseholdRoles
{
    public const string HttpClientName = nameof(HouseholdsRoles);
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan FailureLifetime = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Counts the changes of a household, so an answer asked for before a change is not kept after it.</summary>
    private readonly ConcurrentDictionary<Guid, int> _changes = new();

    public async Task<HouseholdRole?> GetRoleAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
        (await MembersAsync(householdId, cancellationToken)).TryGetValue(userId, out var member) ? member.Role : null;

    public async Task<string?> GetNameAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
        (await MembersAsync(householdId, cancellationToken)).TryGetValue(userId, out var member) ? member.Name ?? member.DisplayName : null;

    public async Task<string?> GetHouseholdNameAsync(Guid householdId, CancellationToken cancellationToken)
    {
        var key = NameKey(householdId);
        if (cache.TryGetValue(key, out string? known))
        {
            return known;
        }

        string? name;
        try
        {
            var settings = options.Value;
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.HouseholdsUrl.TrimEnd('/')}/internal/v1/households/{householdId}");
            request.Headers.Add("X-Client-Id", settings.ClientId);
            request.Headers.Add("X-Client-Secret", settings.ClientSecret);
            using var http = clients.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                name = null;
            }
            else
            {
                response.EnsureSuccessStatusCode();
                name = (await response.Content.ReadFromJsonAsync<NameView>(Json, cancellationToken))?.Name;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogNameUnreadable(householdId, exception);
            throw new HouseholdRolesUnavailableException();
        }

        cache.Set(key, name, Lifetime);
        return name;
    }

    public async Task<IReadOnlyList<Guid>> ListAdminsAsync(Guid householdId, CancellationToken cancellationToken) =>
        [.. (await MembersAsync(householdId, cancellationToken)).Where(m => m.Value.Role >= HouseholdRole.Admin).Select(m => m.Key)];

    private async Task<IReadOnlyDictionary<Guid, View>> MembersAsync(Guid householdId, CancellationToken cancellationToken)
    {
        var members = cache.TryGetValue(Key(householdId), out Cached? known) && known is not null
            ? known.Members
            : await LoadAsync(householdId, cancellationToken);
        return members ?? throw new HouseholdRolesUnavailableException();
    }

    public void Forget(Guid householdId)
    {
        _changes.AddOrUpdate(householdId, 1, (_, n) => n + 1);
        cache.Remove(Key(householdId));
        cache.Remove(NameKey(householdId));
        HouseholdsCeilings.Forget(cache, householdId);
    }

    private static (string, Guid) NameKey(Guid householdId) => (nameof(HouseholdsRoles) + "Name", householdId);

    private static (string, Guid) Key(Guid householdId) => (nameof(HouseholdsRoles), householdId);

    private async Task<IReadOnlyDictionary<Guid, View>?> LoadAsync(Guid householdId, CancellationToken cancellationToken)
    {
        var before = _changes.GetValueOrDefault(householdId);
        IReadOnlyDictionary<Guid, View>? members = null;
        try
        {
            var settings = options.Value;
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.HouseholdsUrl.TrimEnd('/')}/internal/v1/households/{householdId}/members");
            request.Headers.Add("X-Client-Id", settings.ClientId);
            request.Headers.Add("X-Client-Secret", settings.ClientSecret);
            using var http = clients.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                members = new Dictionary<Guid, View>();
            }
            else
            {
                response.EnsureSuccessStatusCode();
                var views = await response.Content.ReadFromJsonAsync<List<View>>(Json, cancellationToken);
                members = views?.Where(v => v.IsActive).ToDictionary(v => v.UserId);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnreadable(householdId, exception);
        }

        if (_changes.GetValueOrDefault(householdId) == before)
        {
            cache.Set(Key(householdId), new Cached(members), members is null ? FailureLifetime : Lifetime);
        }

        return members;
    }

    private sealed record NameView(string? Name);

    private sealed record Cached(IReadOnlyDictionary<Guid, View>? Members);

    private sealed record View(Guid UserId, HouseholdRole Role, bool IsActive = true, string? Name = null, string? DisplayName = null);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The name of household {HouseholdId} did not load; the consent request goes without it.")]
    private partial void LogNameUnreadable(Guid householdId, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The members of household {HouseholdId} did not load; its events are held back for now.")]
    private partial void LogUnreadable(Guid householdId, Exception exception);
}

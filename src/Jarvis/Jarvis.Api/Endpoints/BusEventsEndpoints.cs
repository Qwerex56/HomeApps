using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentResults;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Api.Results;
using HomeApps.BuildingBlocks.Application.Abstractions;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.ListBusEvents;
using Jarvis.Domain.Events;
using MediatR;

namespace Jarvis.Api.Endpoints;

/// <summary>
/// household-events 2.4, 2.11: the bus for the app: its history, and one live stream (SSE) of everything the person may
/// see, <c>bus_event</c> with the event's id, the live-only <c>device_state</c> and <c>ping</c>. A client that reconnects
/// with <c>Last-Event-ID</c> first gets what it missed.
/// </summary>
internal sealed class BusEventsEndpoints : IEndpoint
{
    /// <summary>Configuration key that overrides <see cref="MaxLifetime"/> (tests use a short one).</summary>
    internal const string LifetimeSetting = "Jarvis:StreamLifetime";

    internal static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var events = app.MapVersionedGroup("/jarvis/api").MapGroup("/events").WithTags("Events").RequireFirstParty();

        events.MapGet("/", async (string? scope, string? householdId, string? since, string? limit, ICurrentUser user, ISender sender, IEventStreamRegistry streams, CancellationToken ct) =>
        {
            if (streams.IsBlocked(user.RequiredUserId))
            {
                return Result.Fail(EventErrors.Forbidden).ToHttpResult();
            }

            // Read as text, so a limit that is no number answers with the same code as one out of range.
            int? size = null;
            if (!string.IsNullOrEmpty(limit))
            {
                size = int.TryParse(limit, out var parsed) ? parsed : 0;
            }

            return (await sender.Send(new ListBusEventsQuery(user.RequiredUserId, scope, householdId, since, size), ct)).ToHttpResult();
        })
            .Produces<IReadOnlyList<BusEventView>>();

        events.MapGet("/stream", (string? lastEventId, HttpRequest request, ICurrentUser user, ISender sender, IEventStreamRegistry streams, IConfiguration configuration, TimeProvider time, CancellationToken ct) =>
        {
            if (streams.IsBlocked(user.RequiredUserId))
            {
                return Result.Fail(EventErrors.Forbidden).ToHttpResult();
            }

            // The header is what a reconnecting client sends; something that is no event id asks for nothing missed.
            var header = request.Headers["Last-Event-ID"].ToString();
            var last = Guid.TryParse(string.IsNullOrEmpty(header) ? lastEventId : header, out var id) ? id : (Guid?)null;
            return TypedResults.ServerSentEvents(ReadAsync(
                streams, sender, time, user.RequiredUserId, last, configuration.GetValue<TimeSpan?>(LifetimeSetting) ?? MaxLifetime, ct));
        });
    }

    internal static IAsyncEnumerable<SseItem<string>> ReadAsync(
        IEventStreamRegistry streams, ISender sender, TimeProvider time, Guid userId, Guid? lastEventId, TimeSpan maxLifetime,
        CancellationToken requestAborted = default) =>
        ReadForAsync(streams, sender, time, userId, null, lastEventId, maxLifetime, requestAborted);

    /// <summary>The stream of a person, or with a <paramref name="grant"/> of a connected app acting for them (2.14).</summary>
    internal static async IAsyncEnumerable<SseItem<string>> ReadForAsync(
        IEventStreamRegistry streams, ISender sender, TimeProvider time, Guid userId, ExternalGrant? grant, Guid? lastEventId,
        TimeSpan maxLifetime, [EnumeratorCancellation] CancellationToken requestAborted = default)
    {
        // A client that has seen no event yet gets a place to catch up from, taken before it starts listening.
        var cursor = lastEventId is null ? Guid.CreateVersion7(time.GetUtcNow()) : (Guid?)null;

        // Subscribed before the history is read, so nothing falls between the two.
        using var subscription = streams.Subscribe(userId, grant);

        // The stream ends after the lifetime so the client reconnects with a fresh token.
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(requestAborted, subscription.Closed);
        lifetime.CancelAfter(maxLifetime);
        var cancellationToken = lifetime.Token;
        if (cancellationToken.IsCancellationRequested)
        {
            yield break;
        }

        // Sends the response headers at once.
        yield return Ping(cursor);

        var replayed = new HashSet<Guid>();
        var after = lastEventId;
        while (after is { } since && !cancellationToken.IsCancellationRequested)
        {
            var missed = await MissedAsync(sender, userId, grant, since, cancellationToken);
            if (missed is null)
            {
                yield break;
            }

            foreach (var busEvent in missed)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    yield break;
                }

                replayed.Add(busEvent.Id!.Value);
                yield return Item(new StreamFrame(StreamFrame.BusEvent, busEvent));
            }

            after = missed.Count == ListBusEventsQuery.MaxLimit ? missed[^1].Id : null;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(KeepAlive);
            StreamFrame? frame = null;
            var ended = false;
            try
            {
                ended = !await subscription.Reader.WaitToReadAsync(wait.Token);
                if (!ended)
                {
                    subscription.Reader.TryRead(out frame);
                }
            }
            catch (OperationCanceledException)
            {
                // Quiet for a while (a ping keeps proxies from closing the stream), or the stream is over.
            }

            if (ended || cancellationToken.IsCancellationRequested)
            {
                yield break;
            }

            if (frame is null)
            {
                yield return Ping();
            }
            else if (frame.Data.Id is not { } id || !replayed.Contains(id))
            {
                yield return Item(frame);
            }
        }
    }

    /// <summary>The next page of missed events, or <c>null</c> when it cannot be read now: the client comes back with the same id.</summary>
    private static async Task<IReadOnlyList<BusEventView>?> MissedAsync(ISender sender, Guid userId, ExternalGrant? grant, Guid since, CancellationToken cancellationToken)
    {
        try
        {
            var result = await sender.Send(
                new ListBusEventsQuery(userId, Since: since.ToString(), Limit: ListBusEventsQuery.MaxLimit, Grant: grant), cancellationToken);
            return result.IsSuccess ? result.Value : null;
        }
        catch (Exception exception) when (exception is HouseholdRolesUnavailableException or OperationCanceledException)
        {
            return null;
        }
    }

    private static SseItem<string> Ping(Guid? cursor = null) => new("{}", "ping") { EventId = cursor?.ToString() };

    private static SseItem<string> Item(StreamFrame frame) =>
        new(JsonSerializer.Serialize(frame.Data, Json), frame.Event) { EventId = frame.Data.Id?.ToString() };
}

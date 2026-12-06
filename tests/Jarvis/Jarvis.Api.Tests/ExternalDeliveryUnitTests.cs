using System.Net.ServerSentEvents;
using HomeApps.BuildingBlocks.Application.Abstractions;
using HomeApps.Contracts.Auth;
using HomeApps.Contracts.Households;
using HomeApps.Contracts.Notifications;
using Jarvis.Api.Endpoints;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.DeleteWebhook;
using Jarvis.Application.Events.DeliverWebhook;
using Jarvis.Application.Events.ListBusEvents;
using Jarvis.Application.Events.ListWebhooks;
using Jarvis.Application.Events.RegisterWebhook;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Events;
using MassTransit;
using MassTransit.Testing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.14, 2.15, 2.17 without a database: external streams, deliveries and revocation.</summary>
public sealed class ExternalDeliveryUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _home = Guid.NewGuid();
    private readonly FakeBusEventRepository _events = new();
    private readonly FakeEventWebhookRepository _webhooks = new();
    private readonly FakeHouseholdRoles _roles = new();
    private readonly Sender _receiver = new();
    private readonly Bus _bus = new();
    private readonly EventStreamRegistry _streams;

    public ExternalDeliveryUnitTests()
    {
        _roles.Set[(_home, _user)] = HouseholdRole.Member;
        _streams = new EventStreamRegistry(_roles, new FixedTime(Now));
    }

    [Fact]
    public async Task An_external_stream_catches_up_and_goes_on_with_only_what_was_consented()
    {
        var first = Record("seen", false, 3);
        Record("missed", false, 2);
        Record("missed-location", true, 1);
        using var services = Services();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var grant = Grant();
        await using var stream = BusEventsEndpoints.ReadForAsync(
            _streams, services.GetRequiredService<ISender>(), new FixedTime(Now), _user, grant, first.Id, TimeSpan.FromMinutes(1), timeout.Token)
            .GetAsyncEnumerator(timeout.Token);

        Assert.Equal("ping", await NextAsync(stream));
        Assert.Contains("\"missed\"", await NextAsync(stream, data: true), StringComparison.Ordinal);
        await _streams.PublishAsync(BusEventView.Of(Record("live-location", true, 0)), timeout.Token);
        await _streams.PublishAsync(BusEventView.Of(Record("live", false, 0)), timeout.Token);
        Assert.Contains("\"live\"", await NextAsync(stream, data: true), StringComparison.Ordinal);

        _streams.RevokeSession(grant.SessionId);

        Assert.False(await stream.MoveNextAsync());
        Assert.True(_streams.IsSessionRevoked(grant.SessionId));
        using var again = _streams.Subscribe(_user, grant);
        Assert.True(again.Closed.IsCancellationRequested);
        using var own = _streams.Subscribe(_user);
        Assert.False(own.Closed.IsCancellationRequested);
    }

    [Fact]
    public async Task A_delivery_checks_the_role_and_the_session_again()
    {
        var webhook = Webhook(Guid.NewGuid());
        var view = BusEventView.Of(Record("wanted", false, 0));

        Assert.False(await DeliverAsync(webhook, view, last: false));
        Assert.Equal(1, _receiver.Calls);

        _roles.Set.TryRemove((_home, _user), out _);
        await DeliverAsync(webhook, view, last: false);
        _roles.Set[(_home, _user)] = HouseholdRole.Member;
        _streams.RevokeSession(webhook.SessionId);
        await DeliverAsync(webhook, view, last: false);

        Assert.Equal(1, _receiver.Calls);
    }

    [Fact]
    public async Task The_tenth_delivery_failed_for_good_notifies_the_owner_once()
    {
        var webhook = Webhook(Guid.NewGuid());
        var view = BusEventView.Of(Record("wanted", false, 0));
        _receiver.Error = "no";

        Assert.True(await DeliverAsync(webhook, view, last: false));
        Assert.Equal(0, webhook.ConsecutiveFailures);
        for (var i = 0; i < EventWebhook.MaxFailures + 1; i++)
        {
            await DeliverAsync(webhook, view, last: true);
        }

        Assert.False(webhook.Enabled);
        Assert.Equal([_user], Assert.IsType<NotificationRequested>(Assert.Single(_bus.Published)).UserIds);
    }

    [Fact]
    public async Task The_worker_retries_with_growing_pauses_and_keeps_one_webhooks_order()
    {
        var webhook = Webhook(Guid.NewGuid());
        var first = BusEventView.Of(Record("first", false, 1));
        var second = BusEventView.Of(Record("second", false, 0));
        _receiver.Error = "no";
        var clock = new InstantTime();
        using var services = Services();
        using var worker = new WebhookDeliveryWorker(
            services.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<WebhookDeliveryWorker>.Instance);
        worker.Enqueue(webhook.Id, first);
        worker.Enqueue(webhook.Id, second);

        await worker.StartAsync(CancellationToken.None);
        var attempts = 2 * (WebhookDeliveryWorker.Pauses.Count + 1);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (_receiver.Calls < attempts)
        {
            await Task.Delay(10, timeout.Token);
        }

        await worker.StopAsync(CancellationToken.None);

        Assert.Equal([.. WebhookDeliveryWorker.Pauses, .. WebhookDeliveryWorker.Pauses], clock.Pauses);
        Assert.Equal(
            [.. Enumerable.Repeat(first.Id!.Value, attempts / 2), .. Enumerable.Repeat(second.Id!.Value, attempts / 2)], _receiver.Events);
    }

    [Fact]
    public async Task A_new_session_of_an_app_neither_sees_deletes_nor_counts_the_old_ones_webhooks()
    {
        var old = Guid.NewGuid();
        var kept = Enumerable.Range(0, EventWebhook.MaxPerApp).Select(_ => Webhook(old)).ToList();
        using var services = Services();
        var sender = services.GetRequiredService<ISender>();
        var next = Grant();

        var registered = await sender.Send(new RegisterWebhookCommand(
            _user, "app", next, "example.com", "https://example.com/h", null, "household", _home, null));
        var listed = await sender.Send(new ListWebhooksQuery(_user, next.SessionId));
        var foreign = await sender.Send(new DeleteWebhookCommand(_user, next.SessionId, kept[0].Id));
        var own = await sender.Send(new DeleteWebhookCommand(_user, null, kept[0].Id));

        Assert.True(registered.IsSuccess);
        Assert.Equal(registered.Value.Id, Assert.Single(listed.Value).Id);
        Assert.True(foreign.IsFailed);
        Assert.True(own.IsSuccess);
    }

    [Fact]
    public async Task Revoking_a_session_closes_its_streams_and_disables_its_webhooks()
    {
        var grant = Grant();
        using var subscription = _streams.Subscribe(_user, grant);
        using var services = Services();
        using var harness = new InMemoryTestHarness();
        var consumer = harness.Consumer(() => new WebhookAccessConsumer(services.GetRequiredService<ISender>(), _streams));
        await harness.Start();
        try
        {
            await harness.InputQueueSendEndpoint.Send(new AppSessionRevoked(grant.SessionId, _user, "app", Now));

            Assert.True(await consumer.Consumed.Any<AppSessionRevoked>());
        }
        finally
        {
            await harness.Stop();
        }

        Assert.True(subscription.Closed.IsCancellationRequested);
        Assert.Equal([grant.SessionId], _webhooks.DisabledSessions);
    }

    private static async Task<string> NextAsync(IAsyncEnumerator<SseItem<string>> stream, bool data = false)
    {
        Assert.True(await stream.MoveNextAsync());
        return data ? stream.Current.Data : stream.Current.EventType;
    }

    private ExternalGrant Grant() => new(Guid.NewGuid(), Location: false, Account: false, [_home]);

    private BusEvent Record(string type, bool location, int minutesAgo)
    {
        var at = Now.AddMinutes(-minutesAgo);
        var recorded = BusEvent.Record(EventScope.Household, _home, null, "devices", type, "s", EventVisibility.Member, location, null, at, at);
        _events.Add(recorded);
        return recorded;
    }

    private EventWebhook Webhook(Guid session)
    {
        var webhook = EventWebhook.Register(
            _user, session, "app", "https://example.com/h", "hash", "secret", EventScope.Household, _home, false, [], Now);
        _webhooks.Add(webhook);
        return webhook;
    }

    private async Task<bool> DeliverAsync(EventWebhook webhook, BusEventView view, bool last)
    {
        using var services = Services();
        return (await services.GetRequiredService<ISender>().Send(new DeliverWebhookCommand(webhook.Id, view, last))).Value;
    }

    private ServiceProvider Services() => new ServiceCollection()
        .AddLogging()
        .AddMediatR(c => c.RegisterServicesFromAssembly(typeof(ListBusEventsQuery).Assembly))
        .AddSingleton<IBusEventRepository>(_events)
        .AddSingleton<IEventWebhookRepository>(_webhooks)
        .AddSingleton<IHouseholdRoles>(_roles)
        .AddSingleton<IEventStreamRegistry>(_streams)
        .AddSingleton<ISsrfGuard>(new SsrfGuard())
        .AddSingleton<IWebhookSecrets>(new Secrets())
        .AddSingleton<IWebhookSender>(_receiver)
        .AddSingleton<IEventBus>(_bus)
        .AddSingleton<TimeProvider>(new FixedTime(Now))
        .BuildServiceProvider();

    private sealed class Secrets : IWebhookSecrets
    {
        public string Protect(string secret) => secret;

        public string Unprotect(string encrypted) => encrypted;
    }

    private sealed class Sender : IWebhookSender
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Guid> _events = new();

        public string? Error { get; set; }

        public int Calls => _events.Count;

        public IReadOnlyList<Guid> Events => [.. _events];

        public Task<string?> SendAsync(Uri url, string secret, Guid eventId, string body, CancellationToken cancellationToken)
        {
            _events.Enqueue(eventId);
            return Task.FromResult(Error);
        }
    }

    private sealed class Bus : IEventBus
    {
        public List<object> Published { get; } = [];

        public Task PublishAsync<T>(T integrationEvent, CancellationToken cancellationToken = default)
            where T : class, HomeApps.Contracts.IIntegrationEvent
        {
            Published.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    /// <summary>Every pause is over at once; what was asked for is kept.</summary>
    private sealed class InstantTime : TimeProvider
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<TimeSpan> _pauses = new();

        public IReadOnlyList<TimeSpan> Pauses => [.. _pauses];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _pauses.Enqueue(dueTime);
            return System.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }
}

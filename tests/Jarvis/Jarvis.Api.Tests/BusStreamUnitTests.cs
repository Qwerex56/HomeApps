using System.Collections.Concurrent;
using System.Net;
using System.Net.ServerSentEvents;
using System.Text;
using FluentResults;
using HomeApps.BuildingBlocks.Domain.Errors;
using HomeApps.Contracts.Devices;
using HomeApps.Contracts.Events;
using HomeApps.Contracts.Households;
using Jarvis.Api.Endpoints;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events;
using Jarvis.Application.Events.ListBusEvents;
using Jarvis.Application.Gateway;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Events;
using Jarvis.Infrastructure.Gateway;
using Jarvis.Infrastructure.Persistence;
using MassTransit;
using MassTransit.Testing;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Jarvis.Api.Tests;

/// <summary>household-events S2 without a database: who reads what, the open streams and the roles behind them.</summary>
public sealed class BusStreamUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Home = Guid.NewGuid();
    private static readonly Guid Person = Guid.NewGuid();

    private static BusEvent Event(
        int minute, EventVisibility visibility = EventVisibility.Member, bool location = false, Guid? account = null) =>
        BusEvent.Record(
            account is null ? EventScope.Household : EventScope.Account, Home, account, "devices", $"t{minute}", "s",
            visibility, location, null, Now.AddMinutes(minute - 60), Now.AddMinutes(minute - 60));

    private static (ServiceProvider Services, FakeBusEventRepository Events, FakeHouseholdRoles Roles) Application()
    {
        var events = new FakeBusEventRepository();
        var roles = new FakeHouseholdRoles();
        var services = new ServiceCollection()
            .AddLogging()
            .AddMediatR(c => c.RegisterServicesFromAssembly(typeof(ListBusEventsQuery).Assembly))
            .AddSingleton<IBusEventRepository>(events)
            .AddSingleton<IHouseholdRoles>(roles)
            .AddSingleton<TimeProvider>(new FixedTime(Now))
            .BuildServiceProvider();
        return (services, events, roles);
    }

    [Fact]
    public async Task A_guest_reads_guest_events_only_and_never_a_location()
    {
        var (services, events, roles) = Application();
        roles.Set[(Home, Person)] = HouseholdRole.Guest;
        events.Add(Event(1, EventVisibility.Guest));
        events.Add(Event(2, EventVisibility.Guest, location: true));
        events.Add(Event(3));
        events.Add(Event(4, EventVisibility.OwnerOnly, account: Person));
        events.Add(Event(5, EventVisibility.OwnerOnly, account: Guid.NewGuid()));

        var read = await services.GetRequiredService<ISender>().Send(new ListBusEventsQuery(Person));

        Assert.Equal(["t1", "t4"], read.Value.Select(e => e.Type));
    }

    [Theory]
    [InlineData("nope", null, null, null)]
    [InlineData(null, "x", null, null)]
    [InlineData(null, null, "x", null)]
    [InlineData(null, null, null, 0)]
    [InlineData(null, null, null, 201)]
    public async Task A_bad_query_is_invalid(string? scope, string? household, string? since, int? limit)
    {
        var (services, _, _) = Application();

        var read = await services.GetRequiredService<ISender>().Send(new ListBusEventsQuery(Person, scope, household, since, limit));

        Assert.Equal("jarvis.invalid_query", ((AppError)read.Errors[0]).Code);
    }

    [Fact]
    public async Task A_household_one_is_not_in_is_not_found()
    {
        var (services, _, _) = Application();

        var read = await services.GetRequiredService<ISender>().Send(new ListBusEventsQuery(Person, HouseholdId: Home.ToString()));

        Assert.Equal("households.not_found", ((AppError)read.Errors[0]).Code);
    }

    [Fact]
    public async Task An_event_reaches_only_who_may_see_it_at_that_moment()
    {
        var roles = new FakeHouseholdRoles();
        var registry = new EventStreamRegistry(roles, new FixedTime(Now));
        var guest = Guid.NewGuid();
        roles.Set[(Home, guest)] = HouseholdRole.Guest;
        roles.Set[(Home, Person)] = HouseholdRole.Member;
        using var asGuest = registry.Subscribe(guest);
        using var asMember = registry.Subscribe(Person);

        await registry.PublishAsync(BusEventView.Of(Event(1)), CancellationToken.None);
        await registry.PublishAsync(BusEventView.Of(Event(2, EventVisibility.Guest, location: true)), CancellationToken.None);
        roles.Set.Clear();
        await registry.PublishAsync(BusEventView.Of(Event(3)), CancellationToken.None);

        Assert.False(asGuest.Reader.TryRead(out _));
        Assert.Equal(2, asMember.Reader.Count);
    }

    [Fact]
    public async Task While_households_is_silent_a_recorded_event_ends_the_stream_and_a_live_change_is_dropped()
    {
        var roles = new FakeHouseholdRoles { Down = true };
        var registry = new EventStreamRegistry(roles, new FixedTime(Now));
        using var stream = registry.Subscribe(Person);

        await registry.PublishLiveAsync(BusEventView.Of(Event(1)), CancellationToken.None);
        Assert.False(stream.Closed.IsCancellationRequested);
        await registry.PublishAsync(BusEventView.Of(Event(2)), CancellationToken.None);

        Assert.True(stream.Closed.IsCancellationRequested);
    }

    [Fact]
    public void Eviction_ends_the_persons_streams_and_a_block_refuses_new_ones()
    {
        var registry = new EventStreamRegistry(new FakeHouseholdRoles(), new FixedTime(Now));
        using var mine = registry.Subscribe(Person);
        using var other = registry.Subscribe(Guid.NewGuid());

        registry.Block(Person);
        using var again = registry.Subscribe(Person);

        Assert.True(mine.Closed.IsCancellationRequested);
        Assert.True(again.Closed.IsCancellationRequested);
        Assert.False(other.Closed.IsCancellationRequested);
        registry.Unblock(Person);
        using var after = registry.Subscribe(Person);
        Assert.False(after.Closed.IsCancellationRequested);
    }

    [Fact]
    public async Task A_stream_replays_what_was_missed_then_follows_and_ends_on_eviction()
    {
        var (services, events, roles) = Application();
        roles.Set[(Home, Person)] = HouseholdRole.Member;
        var seen = Event(1);
        var missed = Event(2);
        events.Add(seen);
        events.Add(missed);
        var registry = new EventStreamRegistry(roles, new FixedTime(Now));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var stream = BusEventsEndpoints
            .ReadAsync(registry, services.GetRequiredService<ISender>(), new FixedTime(Now), Person, seen.Id, TimeSpan.FromMinutes(1), timeout.Token)
            .GetAsyncEnumerator(timeout.Token);

        async Task<SseItem<string>> Next()
        {
            Assert.True(await stream.MoveNextAsync());
            return stream.Current;
        }

        Assert.Equal("ping", (await Next()).EventType);
        var replayed = await Next();
        Assert.Equal(("bus_event", missed.Id.ToString()), (replayed.EventType, replayed.EventId));

        // The replayed one arriving live too is not sent twice.
        await registry.PublishAsync(BusEventView.Of(missed), CancellationToken.None);
        await registry.PublishLiveAsync(BusEventView.Of(missed) with { Id = null }, CancellationToken.None);
        var live = await Next();
        Assert.Equal(("device_state", (string?)null), (live.EventType, live.EventId));
        Assert.DoesNotContain("\"id\"", live.Data, StringComparison.Ordinal);

        registry.Evict(Person);
        Assert.False(await stream.MoveNextAsync());
    }

    [Fact]
    public async Task A_stream_without_a_cursor_gets_one_to_catch_up_from()
    {
        var (services, _, roles) = Application();
        var registry = new EventStreamRegistry(roles, new FixedTime(Now));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var stream = BusEventsEndpoints
            .ReadAsync(registry, services.GetRequiredService<ISender>(), new FixedTime(Now), Person, null, TimeSpan.FromMinutes(1), timeout.Token)
            .GetAsyncEnumerator(timeout.Token);

        Assert.True(await stream.MoveNextAsync());

        Assert.Equal("ping", stream.Current.EventType);
        var cursor = Guid.Parse(stream.Current.EventId!);
        Assert.True(cursor.CompareTo(Event(59).Id) > 0);
        Assert.True(cursor.CompareTo(Event(61).Id) < 0);
    }

    [Fact]
    public async Task A_device_state_change_goes_out_live_only_with_the_device_in_its_data()
    {
        var registry = new RecordingRegistry();
        var device = Guid.NewGuid();
        await using var provider = await Consuming<DeviceEventsConsumer>(registry);
        var bus = provider.GetRequiredService<ITestHarness>();

        await bus.Bus.Publish(new DeviceStateChanged(Home, device, "fotel", """{"temperature":19}""", Now));
        await bus.Bus.Publish(new DeviceStateChanged(Home, device, "fotel", "not json", Now));
        await bus.InactivityTask;

        Assert.Empty(registry.Recorded);
        Assert.Equal(2, registry.Live.Count);
        Assert.All(registry.Live, e =>
        {
            Assert.Null(e.Id);
            Assert.Equal(("device.state", "Household", (Guid?)Home), (e.Type, e.Scope, e.HouseholdId));
            Assert.Equal(device, e.Data!.Value.GetProperty("deviceId").GetGuid());
        });
        Assert.Single(registry.Live, e => e.Data!.Value.TryGetProperty("temperature", out var t) && t.GetInt32() == 19);
    }

    [Fact]
    public async Task A_recorded_event_is_published_to_the_streams()
    {
        var registry = new RecordingRegistry();
        var id = Guid.CreateVersion7(Now);
        await using var provider = await Consuming<LiveEventsConsumer>(registry);
        var bus = provider.GetRequiredService<ITestHarness>();

        await bus.Bus.Publish(new BusEventRecorded(
            id, "Household", Home, null, "devices", "device.event.button", "s", "Member", false, Now, """{"clicks":1}""", null, 0));
        await bus.InactivityTask;

        Assert.Empty(registry.Live);
        var sent = Assert.Single(registry.Recorded);
        Assert.Equal(((Guid?)id, (Guid?)Home, "Member"), (sent.Id, sent.HouseholdId, sent.Visibility));
        Assert.Equal(1, sent.Data!.Value.GetProperty("clicks").GetInt32());
    }

    private static async Task<ServiceProvider> Consuming<TConsumer>(IEventStreamRegistry registry)
        where TConsumer : class, IConsumer
    {
        var provider = new ServiceCollection()
            .AddSingleton(registry)
            .AddMassTransitTestHarness(bus => bus.AddConsumer<TConsumer>())
            .BuildServiceProvider(true);
        await provider.GetRequiredService<ITestHarness>().Start();
        return provider;
    }

    private sealed class RecordingRegistry : IEventStreamRegistry
    {
        public ConcurrentQueue<BusEventView> Recorded { get; } = new();

        public ConcurrentQueue<BusEventView> Live { get; } = new();

        public IEventSubscription Subscribe(Guid userId, ExternalGrant? grant = null) => throw new NotSupportedException();

        public void RevokeSession(Guid sessionId)
        {
        }

        public bool IsSessionRevoked(Guid sessionId) => false;

        public Task PublishAsync(BusEventView busEvent, CancellationToken cancellationToken)
        {
            Recorded.Enqueue(busEvent);
            return Task.CompletedTask;
        }

        public Task PublishLiveAsync(BusEventView change, CancellationToken cancellationToken)
        {
            Live.Enqueue(change);
            return Task.CompletedTask;
        }

        public void Evict(Guid userId)
        {
        }

        public void EvictAll()
        {
        }

        public void Block(Guid userId)
        {
        }

        public void Unblock(Guid userId)
        {
        }

        public bool IsBlocked(Guid userId) => false;
    }

    [Fact]
    public void The_history_query_translates_to_sql()
    {
        using var db = new JarvisDbContext(new DbContextOptionsBuilder<JarvisDbContext>().UseNpgsql("Host=unused").Options, null!);
        var filter = new BusEventFilter(Person, [Home], [Home], [Home]);

        var sql = BusEventRepository.Visible(db.BusEvents, filter, Guid.NewGuid(), Now).OrderBy(e => e.Id).Take(5).ToQueryString();

        Assert.Matches("\"Id\"\\)? > ", sql);
    }

    private sealed class Handler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(respond());
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static HouseholdsRoles Roles(Handler handler) => new(
        new Clients(handler), Options.Create(new GatewayOptions { HouseholdsUrl = "http://households:8080" }),
        new MemoryCache(new MemoryCacheOptions()), NullLogger<HouseholdsRoles>.Instance);

    [Fact]
    public async Task Roles_are_kept_until_forgotten_and_a_disabled_member_has_none()
    {
        var disabled = Guid.NewGuid();
        var handler = new Handler(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""[{"userId":"{{Person}}","role":"Admin","isActive":true},{"userId":"{{disabled}}","role":"Member","isActive":false}]""",
                Encoding.UTF8, "application/json"),
        });
        var roles = Roles(handler);

        Assert.Equal(HouseholdRole.Admin, await roles.GetRoleAsync(Home, Person, CancellationToken.None));
        Assert.Null(await roles.GetRoleAsync(Home, disabled, CancellationToken.None));
        Assert.Equal(1, handler.Requests);
        roles.Forget(Home);
        await roles.GetRoleAsync(Home, Person, CancellationToken.None);
        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task An_unknown_household_has_nobody_and_a_failure_is_not_taken_for_that()
    {
        var gone = Roles(new Handler(() => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var down = Roles(new Handler(() => new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        Assert.Null(await gone.GetRoleAsync(Home, Person, CancellationToken.None));
        await Assert.ThrowsAsync<HouseholdRolesUnavailableException>(() => down.GetRoleAsync(Home, Person, CancellationToken.None));
    }
}

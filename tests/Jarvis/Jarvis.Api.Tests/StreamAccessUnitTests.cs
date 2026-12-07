using HomeApps.Contracts.Accounts;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Infrastructure.Events;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>household-events 2.3: which membership or account message ends which open streams, and which role cache goes.</summary>
public sealed class StreamAccessUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Home = Guid.NewGuid();

    [Fact]
    public async Task A_member_who_leaves_loses_their_streams_at_once_and_nobody_elses()
    {
        var (harness, provider, roles, streams) = await Start();
        await using var _ = provider;
        var (leaver, stays) = (Guid.NewGuid(), Guid.NewGuid());
        using var gone = streams.Subscribe(leaver);
        using var kept = streams.Subscribe(stays);

        await harness.Bus.Publish(new MemberLeft(Home, leaver, MemberLeftReason.Removed));
        await harness.InactivityTask;

        Assert.True(gone.Closed.IsCancellationRequested);
        Assert.False(kept.Closed.IsCancellationRequested);
        Assert.Contains(Home, roles.Forgotten);
    }

    [Fact]
    public async Task A_role_change_ends_that_persons_streams_so_they_are_checked_again()
    {
        var (harness, provider, roles, streams) = await Start();
        await using var _ = provider;
        var person = Guid.NewGuid();
        using var stream = streams.Subscribe(person);

        await harness.Bus.Publish(new MemberRoleChanged(Home, person, HouseholdRole.Member, HouseholdRole.Guest));
        await harness.InactivityTask;

        Assert.True(stream.Closed.IsCancellationRequested);
        Assert.Contains(Home, roles.Forgotten);
    }

    [Fact]
    public async Task A_join_only_forgets_the_cached_roles_and_ends_no_stream()
    {
        var (harness, provider, roles, streams) = await Start();
        await using var _ = provider;
        var person = Guid.NewGuid();
        using var stream = streams.Subscribe(person);

        await harness.Bus.Publish(new MemberJoined(Home, Guid.NewGuid(), HouseholdRole.Member));
        await harness.InactivityTask;

        Assert.False(stream.Closed.IsCancellationRequested);
        Assert.Contains(Home, roles.Forgotten);
    }

    [Fact]
    public async Task Ownership_transfer_ends_both_peoples_streams()
    {
        var (harness, provider, roles, streams) = await Start();
        await using var _ = provider;
        var (from, to, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        using var fromStream = streams.Subscribe(from);
        using var toStream = streams.Subscribe(to);
        using var otherStream = streams.Subscribe(other);

        await harness.Bus.Publish(new OwnershipTransferred(Home, "Dom", from, to, OwnershipTransferReason.HandedOver));
        await harness.InactivityTask;

        Assert.True(fromStream.Closed.IsCancellationRequested);
        Assert.True(toStream.Closed.IsCancellationRequested);
        Assert.False(otherStream.Closed.IsCancellationRequested);
        Assert.Contains(Home, roles.Forgotten);
    }

    [Fact]
    public async Task An_archived_household_ends_every_stream()
    {
        var (harness, provider, roles, streams) = await Start();
        await using var _ = provider;
        using var first = streams.Subscribe(Guid.NewGuid());
        using var second = streams.Subscribe(Guid.NewGuid());

        await harness.Bus.Publish(new HouseholdArchived(Home));
        await harness.InactivityTask;

        Assert.True(first.Closed.IsCancellationRequested);
        Assert.True(second.Closed.IsCancellationRequested);
        Assert.Contains(Home, roles.Forgotten);
    }

    [Fact]
    public async Task A_disabled_account_is_refused_until_enabled_again()
    {
        var (harness, provider, _, streams) = await Start();
        await using var _ = provider;
        var person = Guid.NewGuid();
        using var open = streams.Subscribe(person);

        await harness.Bus.Publish(new UserDisabled(person, BySelf: false));
        Assert.True(await harness.Consumed.Any<UserDisabled>());

        Assert.True(open.Closed.IsCancellationRequested);
        using (var refused = streams.Subscribe(person))
        {
            Assert.True(refused.Closed.IsCancellationRequested);
        }

        await harness.Bus.Publish(new UserEnabled(person));
        Assert.True(await harness.Consumed.Any<UserEnabled>());

        using var allowed = streams.Subscribe(person);
        Assert.False(allowed.Closed.IsCancellationRequested);
    }

    [Fact]
    public async Task An_erased_account_is_refused()
    {
        var (harness, provider, _, streams) = await Start();
        await using var _ = provider;
        var person = Guid.NewGuid();

        await harness.Bus.Publish(new UserErased(person));
        await harness.InactivityTask;

        using var refused = streams.Subscribe(person);
        Assert.True(refused.Closed.IsCancellationRequested);
        Assert.True(streams.IsBlocked(person));
    }

    private static async Task<(ITestHarness Harness, ServiceProvider Provider, RecordingRoles Roles, EventStreamRegistry Streams)> Start()
    {
        var roles = new RecordingRoles();
        var streams = new EventStreamRegistry(roles, new FixedTime(Now));
        var provider = new ServiceCollection()
            .AddSingleton<IHouseholdRoles>(roles)
            .AddSingleton<IEventStreamRegistry>(streams)
            .AddMassTransitTestHarness(bus => bus.AddConsumer<StreamAccessConsumer>())
            .BuildServiceProvider(true);
        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();
        return (harness, provider, roles, streams);
    }

    /// <summary>Roles nobody holds; remembers which households were forgotten.</summary>
    private sealed class RecordingRoles : IHouseholdRoles
    {
        public List<Guid> Forgotten { get; } = [];

        public Task<HouseholdRole?> GetRoleAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<HouseholdRole?>(null);

        public Task<IReadOnlyList<Guid>> ListAdminsAsync(Guid householdId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<string?> GetHouseholdNameAsync(Guid householdId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<string?> GetNameAsync(Guid householdId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(null);

        public void Forget(Guid householdId) => Forgotten.Add(householdId);
    }
}

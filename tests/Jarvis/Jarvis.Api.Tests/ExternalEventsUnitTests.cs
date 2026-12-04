using System.Net;
using HomeApps.Contracts.Households;
using Jarvis.Application.Abstractions;
using Jarvis.Application.Events.ListBusEvents;
using Jarvis.Domain.Events;
using Jarvis.Infrastructure.Events;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Jarvis.Api.Tests;

/// <summary>household-events S4 without a database: consent, outgoing addresses and webhook failures.</summary>
public sealed class ExternalEventsUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.20.0.1")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("::1")]
    [InlineData("fc00::1")]
    [InlineData("fe80::1")]
    [InlineData("::ffff:127.0.0.1")]
    public void Inner_addresses_are_not_public(string address) => Assert.False(SsrfGuard.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("http://example.com/hook", false)]
    [InlineData("https://localhost/hook", false)]
    [InlineData("https://[::ffff:127.0.0.1]/hook", false)]
    [InlineData("https://user@example.com/hook", false)]
    [InlineData("https://example.com/hook", true)]
    public void Only_public_https_addresses_are_accepted(string url, bool allowed) =>
        Assert.Equal(allowed, new SsrfGuard().Allows(new Uri(url)));

    [Fact]
    public async Task An_app_reads_only_consented_households_and_no_location_without_consent()
    {
        var user = Guid.NewGuid();
        var allowed = Guid.NewGuid();
        var other = Guid.NewGuid();
        var events = new FakeBusEventRepository();
        var roles = new FakeHouseholdRoles();
        roles.Set[(allowed, user)] = HouseholdRole.Owner;
        roles.Set[(other, user)] = HouseholdRole.Owner;
        events.Add(Event(allowed, "wanted", false));
        events.Add(Event(allowed, "where", true));
        events.Add(Event(other, "other", false));
        using var services = new ServiceCollection()
            .AddLogging()
            .AddMediatR(c => c.RegisterServicesFromAssembly(typeof(ListBusEventsQuery).Assembly))
            .AddSingleton<IBusEventRepository>(events)
            .AddSingleton<IHouseholdRoles>(roles)
            .AddSingleton<TimeProvider>(new FixedTime(Now))
            .BuildServiceProvider();
        var sender = services.GetRequiredService<ISender>();
        var grant = new ExternalGrant(Guid.NewGuid(), Location: false, Account: false, [allowed]);

        var read = await sender.Send(new ListBusEventsQuery(user, Grant: grant));
        var refused = await sender.Send(new ListBusEventsQuery(user, HouseholdId: other.ToString(), Grant: grant));

        Assert.Equal("wanted", Assert.Single(read.Value).Type);
        Assert.True(refused.IsFailed);
    }

    [Fact]
    public void Ten_failed_deliveries_in_a_row_switch_a_webhook_off_once()
    {
        var webhook = EventWebhook.Register(
            Guid.NewGuid(), Guid.NewGuid(), "app", "https://example.com/h", "hash", "secret", EventScope.Account, null, false, [], Now);

        var switched = Enumerable.Range(0, EventWebhook.MaxFailures + 1).Count(_ => webhook.DeliveryFailed("no"));

        Assert.Equal(1, switched);
        Assert.False(webhook.Enabled);
    }

    private static BusEvent Event(Guid household, string type, bool location) => BusEvent.Record(
        EventScope.Household, household, null, "devices", type, "s", EventVisibility.Member, location, null, Now.AddMinutes(-1), Now.AddMinutes(-1));
}

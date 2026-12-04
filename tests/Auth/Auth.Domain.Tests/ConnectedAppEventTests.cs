using Auth.Domain.ConnectedApps;
using Auth.Domain.Identities;
using Auth.Domain.Identities.Events;

namespace Auth.Domain.Tests;

/// <summary>household-events 2.13, 2.17: the session keeps the event consent and announces its end.</summary>
public sealed class ConnectedAppEventTests
{
    [Fact]
    public void A_code_keeps_the_consent_and_none_is_the_default()
    {
        var now = new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
        var grant = new EventGrant(true, true, false, true, [Guid.NewGuid()], "agent.example.com");

        var (allowed, _) = AuthorizationCode.Issue("app", Guid.NewGuid(), "https://a/cb", "challenge", "aud", now, grant);
        var (plain, _) = AuthorizationCode.Issue("app", Guid.NewGuid(), "https://a/cb", "challenge", "aud", now);

        Assert.True(allowed.Events.Webhook);
        Assert.Equal("agent.example.com", allowed.Events.WebhookHost);
        Assert.Equal(grant.HouseholdIds, allowed.Events.HouseholdIds);
        Assert.False(plain.Events.Read);
        Assert.Empty(plain.Events.HouseholdIds);
    }
}

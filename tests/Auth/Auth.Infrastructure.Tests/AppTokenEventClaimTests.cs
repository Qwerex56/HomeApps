using Auth.Domain.ConnectedApps;
using Auth.Domain.Identities;
using Auth.Domain.Identities.Events;
using Auth.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Auth.Infrastructure.Tests;

/// <summary>household-events 2.13, 2.17: the session's consent is in its tokens, and its end is announced.</summary>
public sealed class AppTokenEventClaimTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"auth-keys-{Guid.NewGuid():N}");
    private readonly FixedTime _time = new(A.Now);
    private readonly SigningKeys _keys;
    private readonly TokenIssuer _issuer;

    public AppTokenEventClaimTests()
    {
        var options = Options.Create(new SigningOptions { Issuer = "https://auth.homeapps.test" });
        _keys = new SigningKeys(options, new TestEnvironment("Development", _root));
        _issuer = new TokenIssuer(_keys, options, _time);
    }

    public void Dispose()
    {
        _keys.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void An_app_token_carries_its_session_and_the_consent_also_after_a_refresh()
    {
        var identity = A.Registered(_time, "adam@example.com").Identity;
        var home = Guid.NewGuid();
        var client = ClientInfo.Create("app_agent", "agent").Value;
        var session = identity.ConnectApp(client, "https://app.test/jarvis/mcp", _time,
            new EventGrant(true, true, false, true, [home], "agent.example.com")).Value;
        var refreshed = identity.Refresh(session.Raw, client, _time).Value;

        foreach (var issued in new[] { session, refreshed })
        {
            var jwt = new JsonWebToken(_issuer.IssueAppAccessToken(identity, issued, "app_agent").Value);
            Assert.Equal(session.SessionId.ToString(), jwt.GetClaim("sid").Value);
            Assert.Equal("true", jwt.GetClaim("ev_read").Value, ignoreCase: true);
            Assert.Equal("true", jwt.GetClaim("ev_wh").Value, ignoreCase: true);
            Assert.Equal("true", jwt.GetClaim("ev_acc").Value, ignoreCase: true);
            Assert.False(jwt.TryGetClaim("ev_loc", out _));
            Assert.Equal(home.ToString(), jwt.GetClaim("ev_hh").Value);
            Assert.Equal("agent.example.com", jwt.GetClaim("ev_wh_host").Value);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Signing_an_app_out_announces_the_end_of_its_session_once(bool everywhere)
    {
        var identity = A.Registered(_time, "adam@example.com").Identity;
        var session = identity.ConnectApp(ClientInfo.Create("app_agent", "agent").Value, "https://app.test/jarvis/mcp", _time).Value;
        identity.ClearDomainEvents();

        for (var i = 0; i < 2; i++)
        {
            if (everywhere)
            {
                identity.SignOutEverywhere(_time);
            }
            else
            {
                identity.SignOut(session.SessionId, _time);
            }
        }

        Assert.Equal(session.SessionId, Assert.Single(identity.DomainEvents.OfType<AppSessionEnded>()).SessionId);
    }
}

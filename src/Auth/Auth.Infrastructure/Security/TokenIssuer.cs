using System.Globalization;
using Auth.Application.Abstractions;
using Auth.Domain.ConnectedApps;
using Auth.Domain.Devices;
using Auth.Domain.Identities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Auth.Infrastructure.Security;

/// <summary>
/// RS256 JWTs. Access tokens (RFC 9068 <c>at+jwt</c>) are what every service accepts. Tickets use their own type and
/// the <see cref="TicketAudience"/>, so no service ever takes a ticket for an access token, and vice versa.
/// </summary>
internal sealed class TokenIssuer(SigningKeys keys, IOptions<SigningOptions> options, TimeProvider time) : ITokenIssuer
{
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan DelegatedTokenLifetime = TimeSpan.FromMinutes(5);

    public const string TicketAudience = "homeapps-ticket";
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    private const string AccessTokenType = "at+jwt";
    private const string TicketType = "ticket+jwt";

    private const string Scope = "scope";
    private const string ReactivationScope = "reactivation";
    private const string ExternalLinkScope = "external_link";
    private const string AppScope = "homeapps";

    private static readonly string[] DelegatedMethods = ["delegated"];
    private static readonly string[] DeviceMethods = ["device"];

    /// <summary>Household satellites (S13) act as members with this server role and this client.</summary>
    private const string DeviceRole = "User";
    private const string DeviceClientId = "household-device";
    private const string DeviceActor = "device";
    private const string HouseholdClaim = "household_id";

    private static readonly JsonWebTokenHandler Handler = new() { SetDefaultTimesOnTokenCreation = false };

    public AccessToken IssueAccessToken(Identity identity, IssuedRefreshToken session, RegisteredClient client)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(client);

        var now = time.GetUtcNow();
        var expires = now + AccessTokenLifetime;
        var descriptor = Descriptor(AccessTokenType, client.Audiences, now, expires, new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = identity.Id.ToString(),
            [JwtRegisteredClaimNames.Email] = identity.Email.Value,
            ["role"] = identity.Role.ToString(),
            ["client_id"] = client.ClientId,
            [JwtRegisteredClaimNames.AuthTime] = session.AuthenticatedAt.ToUnixTimeSeconds(),
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
        });
        return new AccessToken(Handler.CreateToken(descriptor), expires);
    }

    public AccessToken IssueDelegatedToken(Identity identity, RegisteredClient service, string actor)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        var now = time.GetUtcNow();
        var expires = now + DelegatedTokenLifetime;
        var descriptor = Descriptor(AccessTokenType, service.Audiences, now, expires, new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = identity.Id.ToString(),
            [JwtRegisteredClaimNames.Email] = identity.Email.Value,
            ["role"] = identity.Role.ToString(),
            ["client_id"] = service.ClientId,
            [JwtRegisteredClaimNames.AuthTime] = now.ToUnixTimeSeconds(),
            ["act"] = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = actor },
            [JwtRegisteredClaimNames.Amr] = DelegatedMethods,
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
        });
        return new AccessToken(Handler.CreateToken(descriptor), expires);
    }

    public AccessToken IssueDeviceToken(DeviceIdentity device, RegisteredClient? service)
    {
        ArgumentNullException.ThrowIfNull(device);

        var now = time.GetUtcNow();
        var expires = now + (service is null ? AccessTokenLifetime : DelegatedTokenLifetime);
        var descriptor = Descriptor(AccessTokenType, service?.Audiences ?? [ClientRegistry.DefaultAudience], now, expires, new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = device.Id.ToString(),
            ["role"] = DeviceRole,
            ["client_id"] = service?.ClientId ?? DeviceClientId,
            [HouseholdClaim] = device.HouseholdId.ToString(),
            [JwtRegisteredClaimNames.AuthTime] = device.PairedAt.ToUnixTimeSeconds(),
            ["act"] = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = service?.ClientId ?? DeviceActor },
            [JwtRegisteredClaimNames.Amr] = service is null ? DeviceMethods : [.. DeviceMethods, .. DelegatedMethods],
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
        });
        return new AccessToken(Handler.CreateToken(descriptor), expires);
    }

    public AccessToken IssueAppAccessToken(Identity identity, IssuedRefreshToken session, string clientId)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        if (session.Audience is null)
        {
            throw new ArgumentException("Only a connected app's session has an audience of its own.", nameof(session));
        }

        var now = time.GetUtcNow();
        var expires = now + AccessTokenLifetime;
        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = identity.Id.ToString(),
            [JwtRegisteredClaimNames.Email] = identity.Email.Value,
            ["role"] = identity.Role.ToString(),
            ["client_id"] = clientId,
            [Scope] = AppScope,
            [JwtRegisteredClaimNames.AuthTime] = session.AuthenticatedAt.ToUnixTimeSeconds(),
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
            ["sid"] = session.SessionId.ToString(),
        };
        AddEventClaims(claims, session.Events);
        var descriptor = Descriptor(AccessTokenType, [session.Audience], now, expires, claims);
        return new AccessToken(Handler.CreateToken(descriptor), expires);
    }

    /// <summary>household-events D7: only what the person allowed is in the token.</summary>
    private static void AddEventClaims(Dictionary<string, object> claims, EventGrant? events)
    {
        if (events is null)
        {
            return;
        }

        foreach (var (name, allowed) in new[]
        {
            ("ev_read", events.Read), ("ev_wh", events.Webhook), ("ev_loc", events.Location), ("ev_acc", events.Account),
        })
        {
            if (allowed)
            {
                claims[name] = true;
            }
        }

        if (events.HouseholdIds.Count > 0)
        {
            claims["ev_hh"] = events.HouseholdIds.Select(id => id.ToString()).ToArray();
        }

        if (events.WebhookHost is { } host)
        {
            claims["ev_wh_host"] = host;
        }
    }

    public string IssueTicket(Ticket ticket)
    {
        var claims = ticket switch
        {
            ReactivationTicket r => new Dictionary<string, object>
            {
                [Scope] = ReactivationScope,
                [JwtRegisteredClaimNames.Sub] = r.IdentityId.ToString(),
                ["method"] = r.Method.ToString(),
            },
            ExternalLinkTicket l => new Dictionary<string, object>
            {
                [Scope] = ExternalLinkScope,
                [JwtRegisteredClaimNames.Sub] = l.IdentityId.ToString(),
                ["provider"] = l.Provider.ToString(),
                ["provider_sub"] = l.Subject,
                [JwtRegisteredClaimNames.Email] = l.Email,
            },
            _ => throw new ArgumentException($"Unknown ticket {ticket?.GetType().Name}.", nameof(ticket)),
        };
        claims[JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString();

        var now = time.GetUtcNow();
        return Handler.CreateToken(Descriptor(TicketType, [TicketAudience], now, now + TicketLifetime, claims));
    }

    public async Task<Ticket?> ReadTicketAsync(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var result = await Handler.ValidateTokenAsync(value, new TokenValidationParameters
        {
            ValidIssuer = options.Value.Issuer,
            ValidAudience = TicketAudience,
            ValidTypes = [TicketType],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            IssuerSigningKeys = keys.ValidationKeys,
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                var now = time.GetUtcNow().UtcDateTime;
                return notBefore <= now + ClockSkew && expires > now - ClockSkew;
            },
        });
        var token = result.SecurityToken as JsonWebToken;
        if (!result.IsValid || token is null)
        {
            return null;
        }

        string Claim(string name) => token.TryGetPayloadValue<string>(name, out var v) ? v : string.Empty;
        if (!Guid.TryParse(Claim(JwtRegisteredClaimNames.Sub), CultureInfo.InvariantCulture, out var identityId))
        {
            return null;
        }

        return Claim(Scope) switch
        {
            ReactivationScope when Enum.TryParse<AuthMethod>(Claim("method"), out var method) =>
                new ReactivationTicket(identityId, method),
            ExternalLinkScope when Enum.TryParse<ExternalProvider>(Claim("provider"), out var provider) =>
                new ExternalLinkTicket(identityId, provider, Claim("provider_sub"), Claim(JwtRegisteredClaimNames.Email)),
            _ => null,
        };
    }

    private SecurityTokenDescriptor Descriptor(
        string type, IEnumerable<string> audiences, DateTimeOffset now, DateTimeOffset expires, Dictionary<string, object> claims)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            TokenType = type,
            Issuer = options.Value.Issuer,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = keys.SigningCredentials,
            Claims = claims,
        };
        foreach (var audience in audiences)
        {
            descriptor.Audiences.Add(audience);
        }

        return descriptor;
    }
}

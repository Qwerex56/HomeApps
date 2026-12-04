using System.Security.Claims;
using HomeApps.BuildingBlocks.Api.Auth;
using Jarvis.Application.Abstractions;

namespace Jarvis.Api.Endpoints;

/// <summary>household-events D7: a connected app as its token describes it: who it is and what the person allowed.</summary>
internal sealed record ConnectedAppCaller(string ClientId, bool Read, bool Webhook, string? WebhookHost, ExternalGrant Grant)
{
    /// <summary><c>null</c> for the app's own tokens (<paramref name="ownAudience"/>) and for tokens without a session.</summary>
    public static ConnectedAppCaller? From(ClaimsPrincipal user, string ownAudience)
    {
        var audiences = user.Claims.Where(c => c.Type == ClaimNames.Audience).Select(c => c.Value).ToList();
        if (audiences.Contains(ownAudience, StringComparer.Ordinal)
            || user.FindFirst(ClaimNames.ClientId)?.Value is not { } clientId
            || !Guid.TryParse(user.FindFirst("sid")?.Value, out var session))
        {
            return null;
        }

        bool Flag(string name) => string.Equals(user.FindFirst(name)?.Value, "true", StringComparison.OrdinalIgnoreCase);
        var households = user.FindAll("ev_hh")
            .Select(c => Guid.TryParse(c.Value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToList();
        return new ConnectedAppCaller(
            clientId, Flag("ev_read"), Flag("ev_wh"), user.FindFirst("ev_wh_host")?.Value,
            new ExternalGrant(session, Flag("ev_loc"), Flag("ev_acc"), households));
    }
}

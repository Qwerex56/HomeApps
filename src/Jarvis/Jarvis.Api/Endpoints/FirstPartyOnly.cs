using FluentResults;
using HomeApps.BuildingBlocks.Api.Auth;
using HomeApps.BuildingBlocks.Api.Results;
using Jarvis.Domain.Events;
using Microsoft.Extensions.Options;

namespace Jarvis.Api.Endpoints;

/// <summary>
/// household-events D7: <c>/jarvis/api</c> is for the app's own tokens (<c>aud</c> = <see cref="JwtOptions.Audience"/>);
/// a connected external app (<c>aud</c> = the MCP resource) is refused on every route of it.
/// </summary>
internal static class FirstPartyOnly
{
    public static TBuilder RequireFirstParty<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var audience = http.RequestServices.GetRequiredService<IOptions<JwtOptions>>().Value.Audience;
            return http.User.Claims.Any(c => (c.Type == ClaimNames.Audience || c.Type == "aud") && string.Equals(c.Value, audience, StringComparison.Ordinal))
                ? await next(context)
                : Result.Fail(EventErrors.Forbidden).ToHttpResult();
        });
}

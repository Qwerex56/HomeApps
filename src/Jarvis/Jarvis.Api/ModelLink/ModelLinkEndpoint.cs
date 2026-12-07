using HomeApps.BuildingBlocks.Api.Auth;
using HomeApps.BuildingBlocks.Api.Endpoints;
using HomeApps.BuildingBlocks.Application.Abstractions;
using Jarvis.Infrastructure.ModelLink;
using Microsoft.Extensions.Options;

namespace Jarvis.Api.ModelLink;

/// <summary>
/// <c>/jarvis/model-link</c> (jarvis-model-per-scope 4.2): the Desktop app lends its local model to JARVIS over this socket.
/// A person's own token only (never a delegated, app or satellite token). Whether anyone's model is used is decided by the
/// model chain (consent, roles), not here: an unused connection just sits idle.
/// </summary>
internal sealed class ModelLinkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/jarvis/model-link", async (HttpContext http, ICurrentUser user, IOptions<JwtOptions> jwt, DesktopModelRegistry registry) =>
        {
            var person = !user.IsDelegated
                && !http.User.HasClaim(c => c.Type == ClaimNames.Household)
                && http.User.Claims.Any(c => (c.Type == ClaimNames.Audience || c.Type == "aud") && string.Equals(c.Value, jwt.Value.Audience, StringComparison.Ordinal));
            if (!person)
            {
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "jarvis.model_link_person_only",
                    detail: "Only a person's own token may open the model link.");
            }

            if (!http.WebSockets.IsWebSocketRequest)
            {
                return Results.BadRequest();
            }

            var userId = user.RequiredUserId;
            using var socket = await http.WebSockets.AcceptWebSocketAsync();
            using var connection = new DesktopModelConnection(socket);
            registry.Add(userId, connection);
            try
            {
                await connection.SendAsync("""{"type":"ready"}""", http.RequestAborted);
                await connection.ReceiveLoopAsync(http.RequestAborted);
            }
            finally
            {
                registry.Remove(userId, connection.Id);
                await connection.CloseAsync();
            }

            return Results.Empty;
        }).WithTags("JARVIS");
    }
}
